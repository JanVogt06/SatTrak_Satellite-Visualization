using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Geo
{
    public class Atmosphere : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Georeference _georeference;
        [SerializeField] private Camera _camera;
        [SerializeField] private DayNightSystem _dayNight;
        [SerializeField] private Shader _skyShader;

        [Header("Look")]
        [Tooltip("Distance in metres at sea level after which about two thirds of the light is haze")]
        [SerializeField] private float _visibility = 75000f;

        [Tooltip("Height in metres above which the sky is not drawn")]
        [SerializeField] private float _maxHeight = 1500000f;

        [SerializeField] private Color _dayHaze = new(0.72f, 0.81f, 0.91f);
        [SerializeField] private Color _dayZenith = new(0.24f, 0.44f, 0.76f);
        [SerializeField] private Color _nightHaze = new(0.09f, 0.12f, 0.19f);
        [SerializeField] private Color _nightZenith = new(0.02f, 0.03f, 0.07f);

        private static readonly int CenterId = Shader.PropertyToID("_AtmosphereCenter");
        private static readonly int SunId = Shader.PropertyToID("_AtmosphereSun");
        private static readonly int HazeId = Shader.PropertyToID("_AtmosphereHaze");
        private static readonly int ZenithId = Shader.PropertyToID("_AtmosphereZenith");
        private static readonly int HeightId = Shader.PropertyToID("_AtmosphereCameraHeight");
        private static readonly int DensityId = Shader.PropertyToID("_AtmosphereDensity");
        private static readonly int DayNightId = Shader.PropertyToID("_DayNightAmount");

        private Material _material;
        private Transform _sky;

        private void Awake()
        {
            _material = new Material(_skyShader) { name = "Sky" };

            _sky = Primitives.Sphere("Sky", 48).transform;
            _sky.SetParent(transform, false);
            var renderer = _sky.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void LateUpdate()
        {
            var p = _camera.transform.position;
            var ecef = _georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(p.x, p.y, p.z));
            double height = Wgs84.EcefToLongitudeLatitudeHeight(ecef).z;

            var c = _georeference.TransformEarthCenteredEarthFixedPositionToUnity(double3.zero);
            var center = new Vector3((float)c.x, (float)c.y, (float)c.z);
            var up = (p - center).normalized;
            bool sunlit = _dayNight.isActiveAndEnabled;
            var towardsSun = sunlit ? _dayNight.SunDirection : (up - _camera.transform.forward).normalized;
            float day = sunlit ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.14f, 0.12f, Vector3.Dot(up, towardsSun))) : 1f;

            Shader.SetGlobalVector(CenterId, new Vector4(center.x, center.y, center.z, (float)(math.length(ecef) - height)));
            Shader.SetGlobalVector(SunId, new Vector4(towardsSun.x, towardsSun.y, towardsSun.z, day));
            Shader.SetGlobalVector(HazeId, Color.Lerp(_nightHaze.linear, _dayHaze.linear, day));
            Shader.SetGlobalVector(ZenithId, Color.Lerp(_nightZenith.linear, _dayZenith.linear, day));
            Shader.SetGlobalFloat(HeightId, (float)height);
            Shader.SetGlobalFloat(DensityId, 1f / _visibility);
            Shader.SetGlobalFloat(DayNightId, sunlit ? 1f : 0f);

            _sky.gameObject.SetActive(height <= _maxHeight);
            _sky.SetPositionAndRotation(p, Quaternion.identity);
            _sky.localScale = Vector3.one * _camera.nearClipPlane * 8f;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}
