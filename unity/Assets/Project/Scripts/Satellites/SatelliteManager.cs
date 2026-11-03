using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Geo;
using Heatmap;
using Satellites.SGP.Propagation;
using Satellites.SGP.TLE;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;

namespace Satellites
{
    public class SatelliteManager : MonoBehaviour
    {

        public static SatelliteManager Instance { get; private set; }

        private const int SatellitesPerFrame = 250;

        [Header("TLE Data")]
        [Tooltip("Endpoint on the hosting server, relative to the page. Empty to use the bundled snapshot only")]
        public string liveTleUrl = "tle/active.txt";

        [Tooltip("Fallback file below StreamingAssets")]
        public string tleSnapshotFile = "tle/active.txt";

        [Header("Prefabs & References")]
        public GameObject satellitePrefab;
        public Georeference georeference;
        public GameObject satelliteParent;
        public HeatmapController heatmapController;
        public TimeSlider.TimeSlider time;

        [Header("Satellite Models")]
        [Tooltip("Models below StreamingAssets, one picked at random per satellite, loaded when first seen up close")]
        public string[] satelliteModelFiles;

        [Tooltip("Dedicated ISS model below StreamingAssets")]
        public string issModelFile = "models/ISS_stationary.glb";

        [Header("Famous Satellite Models")]
        [Tooltip("Hubble Space Telescope model below StreamingAssets")]
        public string hubbleModelFile;

        [Tooltip("Kepler Space Telescope model below StreamingAssets")]
        public string keplerModelFile;

        [Tooltip("Sentinel 6 model below StreamingAssets")]
        public string sentinelModelFile;

        [Tooltip("Starlink model below StreamingAssets")]
        public string starlinkModelFile;

        private readonly List<int> _tooNearIss = new() { 63520, 49044, 62030, 63129, 63204 };

        [Header("Materials")]
        [Tooltip("Material for satellites in space mode")]
        public Material globalSpaceMaterial;

        public DoubleSlider.Scripts.DoubleSlider altitudeSlider;

        private readonly List<Satellite> _satellites = new();
        public event Action<List<Satellite>> OnSatellitesLoaded;

        private TransformAccessArray _transformAccessArray;
        private NativeArray<Sgp4> _propagators;
        private NativeArray<Vector3> _currentPositions;
        private JobHandle _handle;

        public bool satellitesActive = true;

        [Tooltip("Satellites whose model visibility is checked per frame, in turn")]
        public int modelRefreshPerFrame = 2000;

        [Tooltip("Positions are recomputed for one in this many satellites per frame, in turn")]
        public int propagationPhases = 2;

        [Tooltip("Diameter of the space mode sphere relative to the satellite's own scale")]
        public float sphereSize = 5f;

        private const int InstancesPerDraw = 1023;
        private NativeArray<Matrix4x4> _sphereMatrices;
        private NativeArray<bool> _drawSphere;
        private Mesh _sphereMesh;
        private float _sphereScale;
        private int _phase;
        private SatelliteModelController _modeReference;

        private int _refreshCursor;

        private bool _ready;

        private Dictionary<int, string> famousModelFiles;

        void Awake()
        {
            if (Instance != null && Instance != this)
                Destroy(this);
            else
                Instance = this;
        }

        void Start()
        {
            Debug.Log("SatelliteManager: Start");

            famousModelFiles = new Dictionary<int, string>
            {
                { 20580, hubbleModelFile },
                { 56217, keplerModelFile },
                { 46984, sentinelModelFile },
                { 63147, starlinkModelFile }
            };

            EnableInstancingForMaterial(globalSpaceMaterial);
            StartCoroutine(LoadSatellites());
        }

        private void Update()
        {
            if (!_ready)
            {
                return;
            }

            RefreshModels();

            if (!satellitesActive)
            {
                return;
            }

            if (!_handle.IsCompleted) return;
            _handle.Complete();
            heatmapController.UpdateHeatmap(_currentPositions);

            _phase = (_phase + 1) % Mathf.Max(1, propagationPhases);
            var job = new MoveSatelliteJobParallelForTransform
            {
                CurrentTime = time.CurrentSimulatedTimeUtc,
                EcefToLocalMatrix = georeference.ecefToLocalMatrix,
                OrbitPropagator = _propagators,
                Positions = _currentPositions,
                DrawSphere = _drawSphere,
                SphereScale = _sphereScale,
                SphereMatrices = _sphereMatrices,
                Phase = _phase,
                Phases = Mathf.Max(1, propagationPhases)
            };

            _handle = job.ScheduleByRef(_transformAccessArray);
            _handle.Complete();
            DrawSpheres();
        }

        private void OnDestroy()
        {
            Debug.Log("[SatelliteManager] OnDestroy: Completing JobHandle before disposing NativeArrays.");
            _handle.Complete();

            if (_transformAccessArray.isCreated)
                _transformAccessArray.Dispose();

            if (_propagators.IsCreated)
                _propagators.Dispose();

            if (_currentPositions.IsCreated)
                _currentPositions.Dispose();

            if (_sphereMatrices.IsCreated)
                _sphereMatrices.Dispose();

            if (_drawSphere.IsCreated)
                _drawSphere.Dispose();
        }

        public void OnAltitudeSliderChanged(float min, float max)
        {
            for (int i = 0; i < _satellites.Count; i++)
            {
                var satellite = _satellites[i];
                var timeInMinutes = (time.CurrentSimulatedTimeUtc - satellite.OrbitPropagator.Orbit.Epoch).TotalMinutes;
                var geoCoord = satellite.OrbitPropagator.FindPosition(timeInMinutes).ToGeodetic();
                bool hidden = geoCoord.Altitude < min || (!Mathf.Approximately(altitudeSlider._maxValue, max) && geoCoord.Altitude > max);
                if (hidden)
                    satellite.gameObject.SetActive(false);
                else if (!satellite.gameObject.activeSelf)
                    satellite.gameObject.SetActive(true);
                if (_drawSphere.IsCreated)
                    _drawSphere[i] = !hidden && !satellite.IsISS;
            }
        }

        private void DrawSpheres()
        {
            if (_modeReference == null || _modeReference.IsEarthMode) return;

            var renderParams = new RenderParams(globalSpaceMaterial)
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = false
            };

            for (int start = 0; start < _sphereMatrices.Length; start += InstancesPerDraw)
            {
                int count = Mathf.Min(InstancesPerDraw, _sphereMatrices.Length - start);
                Graphics.RenderMeshInstanced(renderParams, _sphereMesh, 0, _sphereMatrices, count, start);
            }
        }

        private void RefreshModels()
        {
            int count = _satellites.Count;
            int batch = Mathf.Min(modelRefreshPerFrame, count);
            for (int i = 0; i < batch; i++)
            {
                _refreshCursor = (_refreshCursor + 1) % count;
                _satellites[_refreshCursor].modelController.Refresh();
            }
        }

        public List<string> GetSatelliteNames()
        {
            return _satellites.Select(s => s.gameObject.name).ToList();
        }

        public Satellite GetSatelliteByName(string name)
        {
            return _satellites.FirstOrDefault(s => s.gameObject.name == name);
        }

        public List<Satellite> GetAllSatellites()
        {
            return _satellites;
        }

        private IEnumerator LoadSatellites()
        {
            Dictionary<int, Tle> data = null;
            var source = new TleSource(liveTleUrl, tleSnapshotFile);

            yield return source.Load(
                tles => data = tles,
                error => Debug.LogError($"[SatelliteManager] No TLE source available: {error}"));

            if (data == null)
            {
                Debug.LogError("[SatelliteManager] No TLE data received");
                yield break;
            }

            Debug.Log($"[SatelliteManager] Received {data.Count} TLE records");

            int modelledSatellites = 0;
            int created = 0;

            foreach (var tle in data.Values)
            {
                if (CreateSatellite(tle)) modelledSatellites++;

                if (++created % SatellitesPerFrame == 0)
                    yield return null;
            }

            Debug.Log($"Initialized {_satellites.Count} satellites, {modelledSatellites} with models");
            OnSatellitesLoaded?.Invoke(_satellites);

            AllocateTransformAccessArray();
            _ready = _transformAccessArray.isCreated;
        }

        private bool CreateSatellite(Tle tle)
        {
            if (_tooNearIss.Contains((int)tle.NoradNumber)) return true;

            var satelliteGo = Instantiate(satellitePrefab, satelliteParent.transform);
            var satellite = satelliteGo.GetComponent<Satellite>();

            bool modelApplied;
            try
            {
                modelApplied = satellite.Init(tle, satelliteModelFiles, issModelFile, famousModelFiles);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SatelliteManager] Skipped {tle.NoradNumber}: {e.Message}");
                Destroy(satelliteGo);
                return false;
            }

            _satellites.Add(satellite);
            return modelApplied;
        }

        private void EnableInstancingForMaterial(Material mat)
        {
            if (mat == null)
            {
                Debug.LogWarning("Material is null");
                return;
            }

            if (!mat.enableInstancing)
            {
                mat.enableInstancing = true;
                Debug.LogWarning($"GPU instancing enabled for material {mat.name}");
            }
            else
            {
                Debug.LogWarning($"GPU instancing already enabled for material {mat.name}");
            }
        }

        private void AllocateTransformAccessArray()
        {
            if (_satellites.Count == 0)
            {
                Debug.LogError("No satellites available to initialize the TransformAccessArray");
                return;
            }

            Debug.Log($"Initializing TransformAccessArray with {_satellites.Count} satellites");

            _propagators = new NativeArray<Sgp4>(_satellites.Count, Allocator.Persistent);
            _currentPositions = new NativeArray<Vector3>(_satellites.Count, Allocator.Persistent);
            _sphereMatrices = new NativeArray<Matrix4x4>(_satellites.Count, Allocator.Persistent);
            _drawSphere = new NativeArray<bool>(_satellites.Count, Allocator.Persistent);
            _sphereMesh = Primitives.SphereMesh(8);
            _sphereScale = sphereSize * _satellites[0].transform.lossyScale.x;
            _modeReference = _satellites[0].modelController;

            var transforms = new Transform[_satellites.Count];
            for (int i = 0; i < _satellites.Count; i++)
            {
                transforms[i] = _satellites[i].transform;
                _propagators[i] = _satellites[i].OrbitPropagator;
                _drawSphere[i] = !_satellites[i].IsISS;
            }

            _transformAccessArray = new TransformAccessArray(transforms);
            Debug.Log("TransformAccessArray initialized");
        }
    }
}
