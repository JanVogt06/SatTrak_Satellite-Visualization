using Geo;
using UnityEngine;
using UnityEngine.EventSystems;

public class GroundOrbitCamera : MonoBehaviour
{
    [Header("References")]
    public ViewModeController viewModeController;
    public TerrainTiles terrain;

    [Header("Orbit")]
    [Tooltip("Degrees per pixel while dragging with the left mouse button")]
    public float rotationSpeed = 0.18f;

    public float minPitch = 4f;
    public float maxPitch = 89f;

    [Header("Zoom")]
    [Tooltip("Share of the distance one wheel step moves")]
    public float zoomStep = 0.12f;

    public float minDistance = 120f;
    public float maxDistance = 60000f;

    [Header("Pan")]
    [Tooltip("Share of the distance the ground moves per screen height while dragging with the right mouse button")]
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
    private Vector3 _lastMouse;
    private int _button = -1;
    private bool _moving;

    private void LateUpdate()
    {
        if (!viewModeController.IsGroundMode || Cursor.lockState == CursorLockMode.Locked)
        {
            _button = -1;
            _moving = false;
            return;
        }

        if (transform.position != _lastPosition || transform.rotation != _lastRotation) _moving = false;

        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        float wheel = overUi ? 0f : Mathf.Clamp(Input.mouseScrollDelta.y, -3f, 3f);

        for (int button = 0; button <= 2 && _button < 0; button++)
        {
            if (overUi || !Input.GetMouseButtonDown(button)) continue;
            _button = button;
            _lastMouse = Input.mousePosition;
        }

        if (_button >= 0 && !Input.GetMouseButton(_button)) _button = -1;

        if (_button >= 0 || wheel != 0f)
        {
            if (!_moving) TakeOver();
            if (wheel != 0f)
                _targetDistance = Mathf.Clamp(_targetDistance * Mathf.Pow(1f - zoomStep, wheel), minDistance, maxDistance);
            if (_button >= 0) Drag(Input.mousePosition - _lastMouse);
            _lastMouse = Input.mousePosition;
        }

        if (_moving) Move();
    }

    private void TakeOver()
    {
        var angles = transform.eulerAngles;
        _yaw = _targetYaw = angles.y;
        _pitch = _targetPitch = Mathf.DeltaAngle(0f, angles.x);
        _distance = _targetDistance = Mathf.Clamp(DistanceToGround(), minDistance, maxDistance);
        _pivot = _targetPivot = transform.position + transform.forward * _distance;
        _lastPosition = transform.position;
        _lastRotation = transform.rotation;
        _moving = true;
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

    private void Drag(Vector3 delta)
    {
        if (_button == 0)
        {
            _targetYaw += delta.x * rotationSpeed;
            _targetPitch = Mathf.Clamp(_targetPitch - delta.y * rotationSpeed, minPitch, maxPitch);
            return;
        }

        float metres = _distance * panSpeed / Screen.height;
        var heading = Quaternion.Euler(0f, _yaw, 0f);
        _targetPivot -= heading * new Vector3(delta.x, 0f, delta.y) * metres;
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
        viewModeController.freeFlyCameraScript.SyncInitTransform();
    }
}
