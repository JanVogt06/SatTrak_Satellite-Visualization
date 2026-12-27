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
        [SerializeField] private Shader _haloShader;

        [Header("Look")]
        [Tooltip("Distance in metres at sea level after which about two thirds of the light is haze")]
        [SerializeField] private float _visibility = 75000f;

        [Tooltip("Height in metres above which the sky is not drawn")]
        [SerializeField] private float _maxHeight = 1500000f;

        [Tooltip("Heights in metres between which the glow around the globe appears")]
        [SerializeField] private Vector2 _haloHeight = new(1500000f, 6000000f);

        [Range(0f, 2f)] [SerializeField] private float _haloStrength = 0.85f;

        [Header("City lights")]
        [SerializeField] private Texture2D _cityLights;

        [Range(0f, 4f)] [SerializeField] private float _cityLightStrength = 1.4f;

        [Tooltip("Heights in metres between which the lights seen from space appear, below them the streets glow")]
        [SerializeField] private Vector2 _cityLightHeight = new(100000f, 1500000f);

        [Header("Colours")]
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

        private static readonly int AxisXId = Shader.PropertyToID("_EarthAxisX");
        private static readonly int AxisYId = Shader.PropertyToID("_EarthAxisY");
        private static readonly int AxisZId = Shader.PropertyToID("_EarthAxisZ");
        private static readonly int CityLightsId = Shader.PropertyToID("_CityLights");
        private static readonly int CityLightAmountId = Shader.PropertyToID("_CityLightAmount");
        private static readonly int StrengthId = Shader.PropertyToID("_Strength");

        private Material _material;
        private Material _haloMaterial;
        private Transform _sky;
        private Transform _halo;

        private void Awake()
        {
            _material = new Material(_skyShader) { name = "Sky" };
            _haloMaterial = new Material(_haloShader) { name = "Halo" };
            _sky = CreateShell("Sky", 48, _material);
            _halo = CreateShell("Halo", 96, _haloMaterial);
        }

        private Transform CreateShell(string shellName, int segments, Material material)
        {
            var shell = Primitives.Sphere(shellName, segments);
            shell.transform.SetParent(transform, false);
            var renderer = shell.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return shell.transform;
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

            var axes = _georeference.ecefToLocalMatrix;
            Shader.SetGlobalVector(AxisXId, Axis(axes.c0));
            Shader.SetGlobalVector(AxisYId, Axis(axes.c1));
            Shader.SetGlobalVector(AxisZId, Axis(axes.c2));
            Shader.SetGlobalTexture(CityLightsId, _cityLights);
            Shader.SetGlobalFloat(CityLightAmountId, Mathf.InverseLerp(_cityLightHeight.x, _cityLightHeight.y, (float)height) * _cityLightStrength);

            _sky.gameObject.SetActive(height <= _maxHeight);
            _sky.SetPositionAndRotation(p, Quaternion.identity);
            _sky.localScale = Vector3.one * _camera.nearClipPlane * 8f;

            float halo = Mathf.InverseLerp(_haloHeight.x, _haloHeight.y, (float)height) * _haloStrength;
            _halo.gameObject.SetActive(halo > 0f);
            _halo.SetPositionAndRotation(center, Quaternion.identity);
            _halo.localScale = Vector3.one * (float)(Wgs84.SemiMajorAxis * 2.5);
            _haloMaterial.SetFloat(StrengthId, halo);
        }

        private static Vector4 Axis(double4 column)
        {
            var axis = math.normalize(column.xyz);
            return new Vector4((float)axis.x, (float)axis.y, (float)axis.z, 0f);
        }

        private void OnDestroy()
        {
            Destroy(_material);
            Destroy(_haloMaterial);
        }
    }
}
