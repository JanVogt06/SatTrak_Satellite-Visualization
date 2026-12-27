using System;
using Satellites.SGP.Exception;
using Satellites.SGP.Propagation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Satellites
{
    public class SatelliteOrbit : MonoBehaviour
    {
        private const int Points = 720;
        private const double ShortestMinutes = 180.0;

        private static readonly TimeSpan RefreshAfter = TimeSpan.FromSeconds(2);
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Vector3[] Vertices = new Vector3[Points * 2];
        private static readonly Vector3[] Directions = new Vector3[Points * 2];
        private static readonly Vector2[] Uvs = new Vector2[Points * 2];
        private static int[] _triangles;

        public TimeSlider.TimeSlider time;

        private Sgp4 _propagator;
        private MeshRenderer _line;
        private Mesh _mesh;
        private DateTime _drawnFrom;
        private double4x4 _drawnWith;

        public bool ShouldCalculateOrbit { get; private set; }

        private void Awake() => enabled = ShouldCalculateOrbit;

        public void Initialize(Sgp4 propagator) => _propagator = propagator;

        public void Show(Color color)
        {
            if (_line == null) CreateLine();

            var properties = new MaterialPropertyBlock();
            properties.SetColor(ColorId, color);
            _line.SetPropertyBlock(properties);
            _line.enabled = true;
            _drawnFrom = default;
            ShouldCalculateOrbit = enabled = true;
        }

        public void Hide()
        {
            if (_line != null) _line.enabled = false;
            ShouldCalculateOrbit = enabled = false;
        }

        private void Update()
        {
            var now = time.CurrentSimulatedTimeUtc;
            var ecefToLocal = SatelliteManager.Instance.georeference.ecefToLocalMatrix;
            if ((now - _drawnFrom).Duration() <= RefreshAfter && _drawnWith.Equals(ecefToLocal)) return;

            Draw(now, ecefToLocal);
            _drawnFrom = now;
            _drawnWith = ecefToLocal;
        }

        private void Draw(DateTime from, double4x4 ecefToLocal)
        {
            var step = TimeSpan.FromMinutes(Math.Max(_propagator.Orbit.Period, ShortestMinutes) / (Points - 1));
            int count = 0;
            try
            {
                for (; count < Points; count++)
                {
                    var ecef = _propagator.FindPosition(from + step * count).ToEcef();
                    Vertices[count * 2] = Vertices[count * 2 + 1] = math.mul(ecefToLocal, new double4(ecef, 1.0)).xyz.ToVector();
                }
            }
            catch (Exception e) when (e is SatellitePropagationException or DecayedException)
            {
            }

            _mesh.Clear();
            if (count < 2) return;

            for (int i = 0; i < count; i++)
            {
                var along = (Vertices[Mathf.Min(i + 1, count - 1) * 2] - Vertices[Mathf.Max(i - 1, 0) * 2]).normalized;
                Directions[i * 2] = Directions[i * 2 + 1] = along;
                float progress = i / (count - 1f);
                Uvs[i * 2] = new Vector2(progress, -1f);
                Uvs[i * 2 + 1] = new Vector2(progress, 1f);
            }

            _mesh.SetVertices(Vertices, 0, count * 2);
            _mesh.SetNormals(Directions, 0, count * 2);
            _mesh.SetUVs(0, Uvs, 0, count * 2);
            _mesh.SetTriangles(Triangles(), 0, (count - 1) * 6, 0, false);
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e9f);
        }

        private static int[] Triangles()
        {
            if (_triangles != null) return _triangles;

            _triangles = new int[(Points - 1) * 6];
            for (int i = 0; i < Points - 1; i++)
            {
                int at = i * 2;
                new[] { at, at + 1, at + 2, at + 1, at + 3, at + 2 }.CopyTo(_triangles, i * 6);
            }

            return _triangles;
        }

        private void CreateLine()
        {
            _mesh = new Mesh { name = "Orbit" };
            _mesh.MarkDynamic();

            var line = new GameObject($"Orbit {name}", typeof(MeshFilter), typeof(MeshRenderer));
            line.GetComponent<MeshFilter>().sharedMesh = _mesh;
            _line = line.GetComponent<MeshRenderer>();
            _line.sharedMaterial = SatelliteManager.Instance.orbitMaterial;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
        }

        private void OnDestroy()
        {
            if (_line != null) Destroy(_line.gameObject);
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
