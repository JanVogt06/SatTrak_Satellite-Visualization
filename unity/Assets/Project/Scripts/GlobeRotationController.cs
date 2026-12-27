using Geo;
using Unity.Mathematics;
using UnityEngine;

public class GlobeRotationController : MonoBehaviour
{
    [Header("Mode Switch")]
    public FreeFlyCamera freeFlyCamera;
    public Georeference georeference;
    public ViewModeController viewModeController;
    public PointerGestures gestures;
    public float fovThreshold = 70f;

    [Header("Orbit Settings")]
    [Tooltip("Turn of the globe relative to the pointer, 1 keeps the place under the pointer")]
    public float grip = 1f;

    [Tooltip("How fast the globe comes to rest after letting go")]
    public float inertiaDamping = 3f;

    [Tooltip("Highest latitude in degrees the camera reaches")]
    public float maxLatitude = 85f;

    [Header("Zoom")]
    [Tooltip("Lowest and highest camera height above the globe in metres")]
    public Vector2 heightRange = new Vector2(1500000f, 45000000f);

    [Header("Smoothing")]
    public float smoothFactor = 9f;

    private Camera _camera;
    private Vector2 _place, _targetPlace;
    private double _height, _targetHeight;
    private Vector2 _speed;

    private void Awake() => _camera = GetComponent<Camera>();

    private void Start() => InitializeOrbit();

    private void Update()
    {
        bool spaceMode = viewModeController.IsSpaceMode;
        freeFlyCamera.enabled = !spaceMode;
        if (!spaceMode || viewModeController.IsFlying) return;

        _targetHeight = math.clamp(_targetHeight * gestures.Zoom, heightRange.x, heightRange.y);

        var drag = gestures.Turn + gestures.Move;
        float step = Mathf.Max(Time.deltaTime, 0.001f);
        if (gestures.Pressed)
        {
            Turn(drag);
            var speed = gestures.Glides ? drag / step : Vector2.zero;
            _speed = Vector2.Lerp(_speed, speed, 1f - Mathf.Exp(-20f * step));
        }
        else if (drag != Vector2.zero)
        {
            Turn(drag);
            _speed = Vector2.zero;
        }
        else if (_speed.sqrMagnitude > 1e-6f)
        {
            Turn(_speed * step);
            _speed *= Mathf.Exp(-inertiaDamping * step);
        }

        float blend = 1f - Mathf.Exp(-smoothFactor * Time.deltaTime);
        _place = Vector2.Lerp(_place, _targetPlace, blend);
        _height = math.lerp(_height, _targetHeight, blend);
        Apply();
    }

    private void Turn(Vector2 drag)
    {
        double metres = _height * 2.0 * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        var degrees = drag * (float)math.degrees(metres / Wgs84.SemiMajorAxis) * grip;
        float narrowing = Mathf.Max(Mathf.Cos(_targetPlace.y * Mathf.Deg2Rad), 0.25f);
        _targetPlace.x -= degrees.x / narrowing;
        _targetPlace.y = Mathf.Clamp(_targetPlace.y - degrees.y, -maxLatitude, maxLatitude);
    }

    private void Apply()
    {
        var pose = GlobePose.LookingAt(new double3(_place.x, _place.y, 0.0), 90f, (float)_height);
        var position = georeference.TransformEarthCenteredEarthFixedPositionToUnity(pose.Position);
        transform.SetPositionAndRotation(new Vector3((float)position.x, (float)position.y, (float)position.z), pose.Rotation(georeference));
    }

    public void InitializeOrbit()
    {
        var p = transform.position;
        var here = Wgs84.EcefToLongitudeLatitudeHeight(
            georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(p.x, p.y, p.z)));
        _place = _targetPlace = new Vector2((float)here.x, (float)here.y);
        _height = _targetHeight = here.z;
        _speed = Vector2.zero;
    }
}
