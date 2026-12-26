using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace Heatmap
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class HeatmapController : MonoBehaviour
    {
        [Tooltip("Switched off while the heatmap is shown, the colours need an evenly lit globe")]
        public Toggle DayNightSystemToggle;

        [Tooltip("Legend")]
        public GameObject heatMapHelper;

        [Tooltip("Distance in metres on the globe up to which a satellite counts for a place")]
        [SerializeField] private float _influenceRadius = 1000000f;

        [Tooltip("Satellites within the distance that give the strongest colour")]
        [SerializeField] private float _fullDensity = 100f;

        [Tooltip("Frames over which one update of all colours is spread")]
        [SerializeField] private int _framesPerUpdate = 4;

        private Mesh _mesh;
        private MeshRenderer _renderer;
        private NativeArray<float3> _localVertices;
        private NativeArray<float3> _vertices;
        private NativeArray<float3> _directions;
        private NativeArray<Color> _colors;
        private bool _visible;
        private bool _hadDayNight;
        private int _slice;

        private void Awake()
        {
            _mesh = GetComponent<MeshFilter>().mesh;
            _renderer = GetComponent<MeshRenderer>();
            _renderer.enabled = false;
            heatMapHelper.SetActive(false);

            var vertices = _mesh.vertices;
            _localVertices = new NativeArray<float3>(vertices.Length, Allocator.Persistent);
            for (int i = 0; i < vertices.Length; i++) _localVertices[i] = vertices[i];
            _vertices = new NativeArray<float3>(vertices.Length, Allocator.Persistent);
            _colors = new NativeArray<Color>(vertices.Length, Allocator.Persistent);
        }

        private void OnDestroy()
        {
            _localVertices.Dispose();
            _vertices.Dispose();
            _colors.Dispose();
            if (_directions.IsCreated) _directions.Dispose();
        }

        public void ChangeVisibility(bool visible)
        {
            if (visible) _hadDayNight = DayNightSystemToggle.isOn;
            DayNightSystemToggle.isOn = !visible && _hadDayNight;

            _visible = visible;
            _slice = -1;
            _renderer.enabled = visible;
            heatMapHelper.SetActive(visible);
        }

        public void UpdateHeatmap(NativeArray<Vector3> satellites, NativeArray<bool> shown, float3 earthCenter)
        {
            if (!_visible) return;

            if (!_directions.IsCreated) _directions = new NativeArray<float3>(satellites.Length, Allocator.Persistent);
            for (int i = 0; i < _vertices.Length; i++)
                _vertices[i] = math.normalize((float3)transform.TransformDirection(_localVertices[i]));

            bool first = _slice < 0;
            _slice = first ? 0 : (_slice + 1) % _framesPerUpdate;
            float chord = _influenceRadius / (float)Geo.Wgs84.SemiMajorAxis;

            new HeatmapDensityJob
            {
                Vertices = _vertices,
                Satellites = satellites,
                Visible = shown,
                Center = earthCenter,
                InfluenceCosine = 1f - chord * chord * 0.5f,
                FullDensity = _fullDensity,
                First = _slice,
                Step = first ? 1 : _framesPerUpdate,
                Directions = _directions,
                Colors = _colors
            }.Run();

            _mesh.SetColors(_colors);
        }
    }
}
