using Geo;
using Satellites;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Camera))]
public class FreeFlyCamera : MonoBehaviour
{
    [Header("Look")]
    [Tooltip("Sensitivity of mouse rotation")]
    [SerializeField] private float _mouseSense = 1.8f;

    [Header("Movement")]
    [Tooltip("Lowest camera movement speed in metres per second, used close to the ground")]
    [SerializeField] private float _minimumSpeed = 20f;

    [Tooltip("Camera movement speed per metre above the ground, so it passes at the same rate at any height")]
    [SerializeField] private float _speedPerAltitude = 0.3f;

    [Tooltip("Speed multiplier while holding the boost key")]
    [SerializeField] private float _boostFactor = 10f;

    [Tooltip("Terrain used to measure the height above the ground")]
    [SerializeField] private TerrainTiles _terrain;

    [Tooltip("Lowest camera height above the ground in metres")]
    [SerializeField] private float _minimumHeight = 5f;

    [SerializeField] private KeyCode _boostSpeed = KeyCode.LeftShift;
    [SerializeField] private KeyCode _moveUp = KeyCode.Space;
    [SerializeField] private KeyCode _moveDown = KeyCode.C;

    [Header("Touch")]
    [SerializeField] private FlightTouch _touch;

    [Tooltip("Degrees the view turns while a finger crosses the height of the screen")]
    [SerializeField] private float _touchDegrees = 90f;

    [Header("Satellite names")]
    [SerializeField] private Image crosshairImage;
    [SerializeField] private SatelliteLabelUI satelliteLabelUI;

    [Tooltip("Largest angle in degrees between the crosshair and the satellite it names")]
    [SerializeField] private float maxSelectionAngle = 0.2f;

    [Tooltip("Distance in metres beyond which satellites are not named")]
    [SerializeField] private float maxDistance = 1000000f;

    [Header("Mode")]
    public Button cameraButton;
    public Button inspectorButton;
    public bool cameraModeAllowed = true;

    private float _yaw;
    private float _pitch;
    private bool _flying;
    private bool _hadPointer;
    private bool _byTouch;

    public bool IsFlying => _flying;

    private void Start()
    {
        if (CrosshairSettings.selectedSprite != null)
        {
            crosshairImage.sprite = CrosshairSettings.selectedSprite;
            crosshairImage.color = CrosshairSettings.selectedColor;
        }

        cameraButton.onClick.AddListener(() => SetFlying(true));
        cameraButton.gameObject.AddComponent<PointerLockButton>();
        inspectorButton.onClick.AddListener(() => SetFlying(false));
        SyncRotation();
        SetFlying(false);
    }

    public void AllowFlying(bool allowed)
    {
        cameraModeAllowed = allowed;
        if (!allowed) satelliteLabelUI.Hide();
        SetFlying(_flying);
    }

    private void SetFlying(bool flying)
    {
        _flying = flying && cameraModeAllowed;
        _hadPointer = false;
        _byTouch = _flying && PointerGestures.UsesTouch;
        _touch.gameObject.SetActive(_byTouch);
        Cursor.lockState = _flying && !_byTouch ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !_flying;
        crosshairImage.gameObject.SetActive(_flying);

        cameraButton.interactable = cameraModeAllowed;
        cameraButton.GetComponent<HudButton>().Selected = _flying;
        inspectorButton.GetComponent<HudButton>().Selected = !_flying;
        if (_flying) EventSystem.current.SetSelectedGameObject(null);
    }

    private void OnDestroy()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Update()
    {
        if (!_flying) return;

        if (_byTouch)
        {
            Turn(_touch.Look * _touchDegrees);
            Fly(new Vector3(_touch.Stick.x, 0f, _touch.Stick.y), _touch.Stick.magnitude > 0.95f ? 3f : 1f);
            NameSatellite();
            return;
        }

        bool hasPointer = PointerLockButton.HasPointer;
        if (Input.GetKeyDown(KeyCode.Escape) || _hadPointer && !hasPointer)
        {
            SetFlying(false);
            return;
        }

        _hadPointer = hasPointer;
        if (!hasPointer) return;

        Look();
        Move();
        NameSatellite();
    }

    private void Look() => Turn(new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * _mouseSense);

    private void Turn(Vector2 degrees)
    {
        _yaw += degrees.x;
        _pitch = Mathf.Clamp(_pitch - degrees.y, -90f, 90f);
        transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
    }

    private void Move()
    {
        var direction = new Vector3(
            Axis(KeyCode.D, KeyCode.RightArrow) - Axis(KeyCode.A, KeyCode.LeftArrow),
            Axis(_moveUp, _moveUp) - Axis(_moveDown, _moveDown),
            Axis(KeyCode.W, KeyCode.UpArrow) - Axis(KeyCode.S, KeyCode.DownArrow));
        Fly(direction.normalized, Input.GetKey(_boostSpeed) ? _boostFactor : 1f);
    }

    private void Fly(Vector3 direction, float boost)
    {
        if (direction == Vector3.zero) return;

        float speed = Mathf.Max(_minimumSpeed, _terrain.HeightAboveGround(transform.position) * _speedPerAltitude) * boost;
        transform.Translate(direction * speed * Time.deltaTime, Space.Self);

        float height = _terrain.HeightAboveGround(transform.position);
        if (height < _minimumHeight) transform.position += Vector3.up * (_minimumHeight - height);
    }

    private static float Axis(KeyCode key, KeyCode alternative) => Input.GetKey(key) || Input.GetKey(alternative) ? 1f : 0f;

    private void NameSatellite()
    {
        var satellite = SatelliteManager.Instance.Nearest(transform.position, transform.forward, maxSelectionAngle, maxDistance);
        if (satellite == null) satelliteLabelUI.Hide();
        else satelliteLabelUI.SetTarget(satellite);
    }

    public void SyncRotation()
    {
        var angles = transform.eulerAngles;
        _yaw = angles.y;
        _pitch = Mathf.DeltaAngle(0f, angles.x);
    }
}
