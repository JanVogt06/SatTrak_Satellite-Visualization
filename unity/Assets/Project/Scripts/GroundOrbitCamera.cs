using Geo;
using UnityEngine;

public class GroundOrbitCamera : MonoBehaviour
{
    [Header("References")]
    public ViewModeController viewModeController;
    public TerrainTiles terrain;

    public PointerGestures gestures;

    [Header("Orbit")]
    [Tooltip("Degrees the view turns while dragging across the height of the screen")]
    public float degreesPerScreen = 150f;

    [Tooltip("The same while looking up into the sky")]
    public float skyDegreesPerScreen = 60f;

    public float minPitch = 4f;
    public float maxPitch = 89f;

    [Header("Zoom")]
    public float minDistance = 120f;
    public float maxDistance = 60000f;

    [Header("Pan")]
    [Tooltip("Share of the distance the ground moves per screen height while dragging with the right mouse button or two fingers")]
    public float panSpeed = 1.2f;

    [Header("Smoothing")]
    public float smoothing = 10f;

    [Tooltip("Lowest camera height above the ground in metres")]
    public float minHeight = 20f;

    private Vector3 _pivot, _targetPivot;
    private float _yaw, _targetYaw;
    private float _pitch, _targetPitch;
    private float _distance, _targetDistance;
    private Vector3 _lastPosition;
    private Quaternion _lastRotation;
    private bool _moving;
    private bool _skyward;

    public bool Touched { get; private set; }

    private void LateUpdate()
    {
        Touched = false;
        if (!viewModeController.IsGroundMode || viewModeController.freeFlyCameraScript.IsFlying)
        {
            _moving = false;
            return;
        }

        if (transform.position != _lastPosition || transform.rotation != _lastRotation) _moving = false;

        if (gestures.Active)
        {
            Touched = true;
            if (!_moving) TakeOver();
            if (_skyward && gestures.Zoom > 1.001f) LeaveSky();
            Drag();
        }

        if (_moving) Move();
    }

    private void TakeOver()
    {
        var angles = transform.eulerAngles;
        _yaw = _targetYaw = angles.y;
        _pitch = _targetPitch = Mathf.DeltaAngle(0f, angles.x);
        _skyward = _pitch < minPitch;
        _distance = _targetDistance = _skyward ? 0f : Mathf.Clamp(DistanceToGround(), minDistance, maxDistance);
        _pivot = _targetPivot = transform.position + transform.forward * _distance;
        _lastPosition = transform.position;
        _lastRotation = transform.rotation;
        _moving = true;
    }

    private void LeaveSky()
    {
        _skyward = false;
        _targetPitch = 25f;
        _targetDistance = 1500f;
        _targetPivot = _pivot + Vector3.down * terrain.HeightAboveGround(_pivot);
    }

    private float DistanceToGround()
    {
        float height = Mathf.Max(terrain.HeightAboveGround(transform.position), minHeight);
        float travelled = 0f;
        for (int i = 0; i < 40 && travelled < maxDistance; i++)
        {
            float above = terrain.HeightAboveGround(transform.position + transform.forward * travelled);
            if (above < 2f) return travelled;
            travelled += Mathf.Max(above, 5f);
        }

        return Mathf.Clamp(height * 3f, minDistance, maxDistance);
    }

    private void Drag()
    {
        _targetYaw -= gestures.Twist;
        if (_skyward)
        {
            var look = (gestures.Turn + gestures.Move) * skyDegreesPerScreen;
            _targetYaw -= look.x;
            _targetPitch = Mathf.Clamp(_targetPitch + look.y, -89f, 60f);
            return;
        }

        _targetDistance = Mathf.Clamp(_targetDistance * gestures.Zoom, minDistance, maxDistance);
        _targetYaw += gestures.Turn.x * degreesPerScreen;
        _targetPitch = Mathf.Clamp(_targetPitch - gestures.Turn.y * degreesPerScreen, minPitch, maxPitch);
        if (gestures.Move == Vector2.zero) return;

        var heading = Quaternion.Euler(0f, _yaw, 0f);
        _targetPivot -= heading * new Vector3(gestures.Move.x, 0f, gestures.Move.y) * (_distance * panSpeed);
        _targetPivot += Vector3.down * terrain.HeightAboveGround(_targetPivot);
    }

    private void Move()
    {
        float blend = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
        _yaw = Mathf.Lerp(_yaw, _targetYaw, blend);
        _pitch = Mathf.Lerp(_pitch, _targetPitch, blend);
        _distance = Mathf.Lerp(_distance, _targetDistance, blend);
        _pivot = Vector3.Lerp(_pivot, _targetPivot, blend);

        var rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        var position = _pivot - rotation * Vector3.forward * _distance;
        float height = terrain.HeightAboveGround(position);
        if (height < minHeight) position += Vector3.up * (minHeight - height);

        transform.SetPositionAndRotation(position, rotation);
        _lastPosition = transform.position;
        _lastRotation = transform.rotation;
        viewModeController.freeFlyCameraScript.SyncRotation();
    }
}
