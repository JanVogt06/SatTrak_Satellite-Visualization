using System;
using System.Collections;
using System.Collections.Generic;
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
        [Tooltip("Models below StreamingAssets for all other satellites, the same one for every satellite of a family")]
        public string[] satelliteModelFiles;

        [Tooltip("Models for satellites whose name starts with the given text, the first match counts")]
        public SatelliteModelRule[] modelRules;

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

        [Header("Shapes")]
        [Tooltip("Simplified models written by tools/build-satellite-shapes.py")]
        public TextAsset shapeData;

        public Material shapeMaterial;

        [Tooltip("Draws the orbits that are switched on")]
        public Material orbitMaterial;

        [Tooltip("Draws lines on the ground below a satellite")]
        public Material groundLineMaterial;

        [Tooltip("Fills the area that sees a satellite")]
        public Material footprintMaterial;

        [Tooltip("Largest extent in metres in space mode")]
        public float spaceModeSize = 105000f;

        [Tooltip("Smallest and largest extent on screen in pixels in space mode")]
        public Vector2 spaceModePixels = new(5f, 36f);

        [Tooltip("Smallest and largest extent on screen in pixels in earth mode")]
        public Vector2 earthModePixels = new(3f, 400f);

        [Tooltip("Extent on screen in pixels above which the more detailed shape is drawn")]
        public float detailPixels = 22f;

        public DoubleSlider.Scripts.DoubleSlider altitudeSlider;

        private readonly List<Satellite> _satellites = new();
        public event Action<List<Satellite>> OnSatellitesLoaded;

        private TransformAccessArray _transformAccessArray;
        private NativeArray<Sgp4> _propagators;
        private NativeArray<Vector3> _currentPositions;

        public bool satellitesActive = true;

        [Tooltip("Satellites whose model visibility is checked per frame, in turn")]
        public int modelRefreshPerFrame = 2000;

        [Tooltip("Positions are recomputed for one in this many satellites per frame, in turn")]
        public int propagationPhases = 2;

        private const int InstancesPerDraw = 1023;
        private const float EarthRadius = 6300000f;
        private readonly Plane[] _planes = new Plane[6];
        private SatelliteShapes _shapes;
        private SatelliteModelCatalog _models;
        private NativeArray<Vector3> _velocities;
        private NativeArray<bool> _visible;
        private NativeArray<bool> _detailed;
        private NativeArray<int> _shapeOf;
        private NativeArray<float> _sizes;
        private NativeArray<int> _selected;
        private NativeArray<float> _selectedSizes;
        private NativeArray<float4> _frustum;
        private NativeArray<int> _starts;
        private NativeArray<int> _counts;
        private NativeArray<Matrix4x4> _matrices;
        private NativeArray<int> _groups;
        private NativeArray<Vector4> _groupColors;
        private NativeArray<Vector4> _tints;
        private readonly Vector4[] _batchTints = new Vector4[InstancesPerDraw];
        private readonly bool[] _groupShown = new bool[SatelliteGroup.All.Length];
        private MaterialPropertyBlock _tintBlock;
        private double4x4 _placedWith;
        private int _phase;
        private SatelliteModelController _modeReference;

        private int _refreshCursor;
        private Vector2 _altitudes = new(float.NegativeInfinity, float.PositiveInfinity);

        private bool _ready;

        private static readonly int TintId = Shader.PropertyToID("_Tint");

        public bool ColorGroups { get; set; }

        public Satellite Followed { get; set; }

        public int[] GroupSizes { get; } = new int[SatelliteGroup.All.Length];

        void Awake()
        {
            if (Instance != null && Instance != this)
                Destroy(this);
            else
                Instance = this;

            Array.Fill(_groupShown, true);
            _tintBlock = new MaterialPropertyBlock();
        }

        void Start()
        {
            _shapes = new SatelliteShapes(shapeData.bytes);
            _models = new SatelliteModelCatalog(modelRules, satelliteModelFiles, new Dictionary<int, string>
            {
                { Satellite.IssId, issModelFile },
                { 20580, hubbleModelFile },
                { 56217, keplerModelFile },
                { 46984, sentinelModelFile },
                { 63147, starlinkModelFile }
            });

            StartCoroutine(LoadSatellites());
        }

        private void Update()
        {
            if (!_ready)
            {
                return;
            }

            if (!satellitesActive)
            {
                return;
            }

            bool moved = !_placedWith.Equals(georeference.ecefToLocalMatrix);
            _placedWith = georeference.ecefToLocalMatrix;
            int phases = moved ? 1 : Mathf.Max(1, propagationPhases);
            _phase = (_phase + 1) % phases;
            var job = new MoveSatelliteJobParallelForTransform
            {
                CurrentTime = time.CurrentSimulatedTimeUtc,
                EcefToLocalMatrix = _placedWith,
                OrbitPropagator = _propagators,
                Positions = _currentPositions,
                Velocities = _velocities,
                Phase = _phase,
                Phases = phases
            };

            job.ScheduleByRef(_transformAccessArray).Complete();
            RefreshSatellites();
            heatmapController.UpdateHeatmap(_currentPositions, _visible, EarthCenter);
            DrawShapes();
        }

        private void OnDestroy()
        {
            if (_transformAccessArray.isCreated)
                _transformAccessArray.Dispose();

            if (_propagators.IsCreated)
                _propagators.Dispose();

            if (_currentPositions.IsCreated)
                _currentPositions.Dispose();

            _shapes?.Release();
            if (!_visible.IsCreated) return;

            _velocities.Dispose();
            _visible.Dispose();
            _detailed.Dispose();
            _shapeOf.Dispose();
            _sizes.Dispose();
            _selected.Dispose();
            _selectedSizes.Dispose();
            _frustum.Dispose();
            _starts.Dispose();
            _counts.Dispose();
            _matrices.Dispose();
            _groups.Dispose();
            _groupColors.Dispose();
            _tints.Dispose();
        }

        public void OnAltitudeSliderChanged(float min, float max)
        {
            bool unlimited = Mathf.Approximately(altitudeSlider._maxValue, max);
            _altitudes = new Vector2(min, unlimited ? float.PositiveInfinity : max) * 1000f;
        }

        public bool IsGroupShown(int group) => _groupShown[group];

        public void ShowGroup(int group, bool shown) => _groupShown[group] = shown;

        public (int aboveHorizon, int high) CountAbove(Vector3 place, Vector3 up)
        {
            int above = 0;
            int high = 0;
            if (!_ready) return (0, 0);

            for (int i = 0; i < _currentPositions.Length; i++)
            {
                float elevation = Vector3.Dot((_currentPositions[i] - place).normalized, up);
                if (elevation > 0f) above++;
                if (elevation > 0.7071f) high++;
            }

            return (above, high);
        }

        private bool IsWithinAltitudes(Vector3 position)
        {
            var ecef = georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(position.x, position.y, position.z));
            double altitude = Wgs84.EcefToLongitudeLatitudeHeight(ecef).z;
            return altitude >= _altitudes.x && altitude <= _altitudes.y;
        }

        private float3 EarthCenter => (float3)_placedWith.c3.xyz;

        private float3x3 EcefToLocal =>
            new((float3)_placedWith.c0.xyz, (float3)_placedWith.c1.xyz, (float3)_placedWith.c2.xyz);

        private void DrawShapes()
        {
            if (!_modeReference.zoomController) return;

            var viewCamera = _modeReference.zoomController.targetCamera;
            bool earthMode = _modeReference.IsEarthMode;
            GeometryUtility.CalculateFrustumPlanes(viewCamera, _planes);
            for (int i = 0; i < _planes.Length; i++)
                _frustum[i] = new float4(_planes[i].normal, _planes[i].distance);

            new SelectSatelliteShapesJob
            {
                Positions = _currentPositions,
                Velocities = _velocities,
                Visible = _visible,
                Detailed = _detailed,
                Shapes = _shapeOf,
                Sizes = _sizes,
                FrustumPlanes = _frustum,
                EcefToLocal = EcefToLocal,
                Camera = viewCamera.transform.position,
                EarthCenter = EarthCenter,
                EarthRadius = EarthRadius,
                PixelsPerRadian = viewCamera.pixelHeight * 0.5f / Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad),
                PixelRange = earthMode ? earthModePixels : spaceModePixels,
                DetailPixels = detailPixels,
                SizeFactor = earthMode ? 1f : spaceModeSize / _modeReference.earthModeSize,
                Selected = _selected,
                SelectedSizes = _selectedSizes,
                Starts = _starts,
                Counts = _counts,
                Matrices = _matrices,
                Groups = _groups,
                GroupColors = _groupColors,
                Tints = _tints
            }.Run();

            var renderParams = new RenderParams(shapeMaterial)
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = false
            };

            if (ColorGroups) renderParams.matProps = _tintBlock;

            for (int shape = 0; shape < _counts.Length; shape++)
            {
                for (int drawn = 0; drawn < _counts[shape]; drawn += InstancesPerDraw)
                {
                    int count = Mathf.Min(InstancesPerDraw, _counts[shape] - drawn);
                    if (ColorGroups)
                    {
                        NativeArray<Vector4>.Copy(_tints, _starts[shape] + drawn, _batchTints, 0, count);
                        _tintBlock.SetVectorArray(TintId, _batchTints);
                    }

                    Graphics.RenderMeshInstanced(renderParams, _shapes.Mesh(shape), 0, _matrices, count, _starts[shape] + drawn);
                }
            }
        }

        private void RefreshSatellites()
        {
            int count = _satellites.Count;
            int batch = Mathf.Min(modelRefreshPerFrame, count);
            for (int i = 0; i < batch; i++)
            {
                _refreshCursor = (_refreshCursor + 1) % count;
                var satellite = _satellites[_refreshCursor];
                bool visible = satellite == Followed
                               || _groupShown[_groups[_refreshCursor]] && IsWithinAltitudes(_currentPositions[_refreshCursor]);
                if (visible != _visible[_refreshCursor])
                {
                    _visible[_refreshCursor] = visible;
                    satellite.gameObject.SetActive(visible);
                }

                var controller = satellite.modelController;
                controller.Refresh();
                bool detailed = controller.ShowsModel;
                _detailed[_refreshCursor] = detailed;
                if (detailed)
                    controller.transform.rotation = SelectSatelliteShapesJob.Rotation(_currentPositions[_refreshCursor],
                        _velocities[_refreshCursor], EarthCenter, EcefToLocal);
            }
        }

        public Satellite Nearest(Vector3 origin, Vector3 direction, float maxAngle, float maxDistance)
        {
            if (!_ready || !satellitesActive) return null;

            int nearest = -1;
            float best = Mathf.Cos(maxAngle * Mathf.Deg2Rad);
            for (int i = 0; i < _currentPositions.Length; i++)
            {
                if (!_visible[i]) continue;
                var offset = _currentPositions[i] - origin;
                float distance = offset.magnitude;
                if (distance > maxDistance) continue;

                float alignment = Vector3.Dot(offset, direction) / distance;
                if (alignment <= best) continue;
                best = alignment;
                nearest = i;
            }

            return nearest < 0 ? null : _satellites[nearest];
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
            AllocateTransformAccessArray();
            _ready = _transformAccessArray.isCreated;
            OnSatellitesLoaded?.Invoke(_satellites);
        }

        private bool CreateSatellite(Tle tle)
        {
            if (_tooNearIss.Contains((int)tle.NoradNumber)) return true;

            var satelliteGo = Instantiate(satellitePrefab, satelliteParent.transform);
            var satellite = satelliteGo.GetComponent<Satellite>();

            bool modelApplied;
            try
            {
                modelApplied = satellite.Init(tle, _models);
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

        private void AllocateTransformAccessArray()
        {
            if (_satellites.Count == 0) return;

            _propagators = new NativeArray<Sgp4>(_satellites.Count, Allocator.Persistent);
            _currentPositions = new NativeArray<Vector3>(_satellites.Count, Allocator.Persistent);
            _velocities = new NativeArray<Vector3>(_satellites.Count, Allocator.Persistent);
            _visible = new NativeArray<bool>(_satellites.Count, Allocator.Persistent);
            _detailed = new NativeArray<bool>(_satellites.Count, Allocator.Persistent);
            _shapeOf = new NativeArray<int>(_satellites.Count, Allocator.Persistent);
            _sizes = new NativeArray<float>(_satellites.Count, Allocator.Persistent);
            _selected = new NativeArray<int>(_satellites.Count, Allocator.Persistent);
            _selectedSizes = new NativeArray<float>(_satellites.Count, Allocator.Persistent);
            _matrices = new NativeArray<Matrix4x4>(_satellites.Count, Allocator.Persistent);
            _frustum = new NativeArray<float4>(_planes.Length, Allocator.Persistent);
            _starts = new NativeArray<int>(_shapes.Count, Allocator.Persistent);
            _counts = new NativeArray<int>(_shapes.Count, Allocator.Persistent);
            _groups = new NativeArray<int>(_satellites.Count, Allocator.Persistent);
            _tints = new NativeArray<Vector4>(_satellites.Count, Allocator.Persistent);
            _groupColors = new NativeArray<Vector4>(SatelliteGroup.All.Length, Allocator.Persistent);
            for (int i = 0; i < _groupColors.Length; i++)
            {
                Vector4 color = SatelliteGroup.All[i].Color.linear;
                color.w = 0.85f;
                _groupColors[i] = color;
            }

            _modeReference = _satellites[0].modelController;

            var transforms = new Transform[_satellites.Count];
            for (int i = 0; i < _satellites.Count; i++)
            {
                transforms[i] = _satellites[i].transform;
                _propagators[i] = _satellites[i].OrbitPropagator;
                _visible[i] = _satellites[i].gameObject.activeSelf;
                _shapeOf[i] = _shapes.IndexOf(_satellites[i].modelController.ModelFile);
                _groups[i] = SatelliteGroup.IndexOf(_satellites[i]);
                GroupSizes[_groups[i]]++;
                _sizes[i] = _satellites[i].modelController.EarthModeSize;
            }

            _transformAccessArray = new TransformAccessArray(transforms);
        }
    }
}
