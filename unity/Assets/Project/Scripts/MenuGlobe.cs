using UnityEngine;
using UnityEngine.Rendering;

public class MenuGlobe : MonoBehaviour
{
    [System.Serializable]
    public struct Ring
    {
        [Tooltip("Radius in earth radii")]
        public float radius;

        [Tooltip("Tilt against the line of sight in degrees")]
        public Vector2 tilt;

        [Tooltip("Degrees per second")]
        public float speed;

        public Color color;
    }

    private const int RingPoints = 160;

    public Material earthMaterial;
    public Shader haloShader;
    public Light sun;
    public Texture2D cityLights;
    public float cityLightStrength = 1.6f;
    public Ring[] rings;

    [Tooltip("Tilt of the globe, decides which part of the earth is in view")]
    public Vector3 tilt = new(-30f, 0f, 14f);

    [Tooltip("Turn of the globe when the menu opens in degrees")]
    public float startAngle = -55f;

    [Tooltip("Degrees the earth turns per second")]
    public float spin = 1.5f;

    [Tooltip("Distance the globe rises from when the menu opens, in earth radii")]
    public float riseFrom = 0.35f;

    public float riseDuration = 2.6f;
    public float lineWidth = 9f;

    private static readonly int CenterId = Shader.PropertyToID("_AtmosphereCenter");
    private static readonly int SunId = Shader.PropertyToID("_AtmosphereSun");
    private static readonly int DayNightId = Shader.PropertyToID("_DayNightAmount");

    private static readonly int AxisXId = Shader.PropertyToID("_EarthAxisX");
    private static readonly int AxisYId = Shader.PropertyToID("_EarthAxisY");
    private static readonly int AxisZId = Shader.PropertyToID("_EarthAxisZ");
    private static readonly int CityLightsId = Shader.PropertyToID("_CityLights");
    private static readonly int CityLightAmountId = Shader.PropertyToID("_CityLightAmount");

    private Transform _earth;
    private Transform[] _rings;
    private Material _haloMaterial;
    private Material _lineMaterial;
    private Vector3 _place;
    private float _angle;
    private float _risen;

    private float Radius => transform.localScale.x * 0.5f;

    private void Awake()
    {
        _place = transform.localPosition;
        _angle = startAngle;
        _haloMaterial = new Material(haloShader) { name = "Halo" };
        _lineMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Orbit" };

        _earth = AddShell("Earth", 128, earthMaterial, 1f);
        AddShell("Halo", 96, _haloMaterial, 1.25f);

        _rings = new Transform[rings.Length];
        for (int i = 0; i < rings.Length; i++) _rings[i] = AddRing(rings[i]);
        LateUpdate();
    }

    private Transform AddShell(string shellName, int segments, Material material, float scale)
    {
        var shell = Primitives.Sphere(shellName, segments);
        shell.transform.SetParent(transform, false);
        shell.transform.localScale = Vector3.one * scale;
        var renderer = shell.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return shell.transform;
    }

    private Transform AddRing(Ring ring)
    {
        var line = new GameObject("Orbit").AddComponent<LineRenderer>();
        line.transform.SetParent(transform, false);
        line.useWorldSpace = false;
        line.sharedMaterial = _lineMaterial;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.widthCurve = new AnimationCurve(new Keyframe(0f, lineWidth * 2.2f), new Keyframe(0.02f, lineWidth), new Keyframe(1f, lineWidth * 0.4f));

        line.colorGradient = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(ring.color, 0.05f), new GradientColorKey(ring.color, 1f) },
            alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.05f), new GradientAlphaKey(0.28f, 0.45f), new GradientAlphaKey(0.16f, 1f) }
        };

        line.positionCount = RingPoints;
        for (int i = 0; i < RingPoints; i++)
        {
            float a = i * Mathf.PI * 2f / (RingPoints - 1);
            line.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * ring.radius * 0.5f);
        }

        return line.transform;
    }

    private void LateUpdate()
    {
        _risen = Mathf.MoveTowards(_risen, 1f, Time.deltaTime / riseDuration);
        float left = 1f - _risen;
        transform.localPosition = _place + Vector3.down * (left * left * left * riseFrom * Radius);

        _angle -= spin * Time.deltaTime;
        var view = transform.parent.rotation;
        _earth.rotation = view * Quaternion.Euler(tilt) * Quaternion.Euler(0f, _angle, 0f);
        for (int i = 0; i < rings.Length; i++)
            _rings[i].rotation = view * Quaternion.Euler(rings[i].tilt.x, 0f, rings[i].tilt.y) * Quaternion.Euler(0f, rings[i].speed * Time.time + i * 97f, 0f);

        var center = transform.position;
        var towardsSun = -sun.transform.forward;
        Shader.SetGlobalVector(CenterId, new Vector4(center.x, center.y, center.z, Radius));
        Shader.SetGlobalVector(SunId, new Vector4(towardsSun.x, towardsSun.y, towardsSun.z, 1f));
        Shader.SetGlobalFloat(DayNightId, 1f);
        Shader.SetGlobalVector(AxisXId, -_earth.right);
        Shader.SetGlobalVector(AxisYId, -_earth.forward);
        Shader.SetGlobalVector(AxisZId, _earth.up);
        Shader.SetGlobalTexture(CityLightsId, cityLights);
        Shader.SetGlobalFloat(CityLightAmountId, cityLightStrength);
    }

    private void OnDestroy()
    {
        Destroy(_haloMaterial);
        Destroy(_lineMaterial);
    }
}
