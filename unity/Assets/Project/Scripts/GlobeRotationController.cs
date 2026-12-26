using Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.EventSystems;

public class GlobeRotationController : MonoBehaviour
{
    private const float EarthRadius = 6371000f;

    [Header("Mode Switch")]
    public FreeFlyCamera freeFlyCamera;
    public Georeference georeference;
    public ViewModeController viewModeController;
    public float fovThreshold = 70f;

    [Header("Orbit Settings")]
    public float rotationSpeed = 0.2f;
    public float inertiaDamping = 3f;
    public float maxPitchUp;
    public float maxPitchDown;

    [Header("Zoom")]
    [Tooltip("Share of the height one wheel step moves")]
    public float zoomStep = 0.1f;

    [Tooltip("Lowest and highest camera height above the globe in metres")]
    public Vector2 heightRange = new Vector2(1500000f, 45000000f);

    [Tooltip("Height in metres at which dragging turns the globe with the full rotation speed")]
    public float fullSpeedHeight = 9000000f;

    [Header("Smoothing")]
    public float smoothFactor = 5f;

    private Vector2 lastMouse;
    private Vector2 inertia;
    private bool dragging;

    private Vector3 pivot;
    private float targetYaw, targetPitch;
    private float currentYaw, currentPitch;
    private float distance, targetDistance;

    void Start()
    {
        InitializeOrbit();
    }

    void Update()
    {
        bool spaceMode = viewModeController.IsSpaceMode;
        freeFlyCamera.enabled = !spaceMode;
        if (!spaceMode || viewModeController.IsFlying)
            return;

        bool overUi = EventSystem.current.IsPointerOverGameObject();

        if (!overUi && Input.GetMouseButtonDown(0))
        {
            dragging = true;
            lastMouse = Input.mousePosition;
            inertia = Vector2.zero;
        }

        float wheel = overUi ? 0f : Mathf.Clamp(Input.mouseScrollDelta.y, -3f, 3f);
        if (wheel != 0f)
        {
            float height = (targetDistance - EarthRadius) * Mathf.Pow(1f - zoomStep, wheel);
            targetDistance = EarthRadius + Mathf.Clamp(height, heightRange.x, heightRange.y);
        }
        distance = Mathf.Lerp(distance, targetDistance, 1f - Mathf.Exp(-smoothFactor * Time.deltaTime));
        float turnSpeed = rotationSpeed * Mathf.Clamp((distance - EarthRadius) / fullSpeedHeight, 0.15f, 1f);

        if (Input.GetMouseButton(0) && dragging)
        {
            Vector2 delta = (Vector2)Input.mousePosition - lastMouse;
            lastMouse = Input.mousePosition;

            targetYaw += delta.x * turnSpeed;
            targetPitch -= delta.y * turnSpeed;
            targetPitch = Mathf.Clamp(targetPitch, maxPitchDown, maxPitchUp);

            inertia = delta / Mathf.Max(Time.deltaTime, 0.001f);
        }

        if (Input.GetMouseButtonUp(0))
            dragging = false;

        if (!dragging && inertia.magnitude > 0.01f)
        {
            targetYaw += inertia.x * turnSpeed * Time.deltaTime;
            targetPitch -= inertia.y * turnSpeed * Time.deltaTime;
            targetPitch = Mathf.Clamp(targetPitch, maxPitchDown, maxPitchUp);

            inertia = Vector2.Lerp(inertia, Vector2.zero, inertiaDamping * Time.deltaTime);
        }

        float blend = 1f - Mathf.Exp(-smoothFactor * Time.deltaTime);
        currentYaw = Mathf.Lerp(currentYaw, targetYaw, blend);
        currentPitch = Mathf.Lerp(currentPitch, targetPitch, blend);

        Quaternion rot = Quaternion.Euler(currentPitch, currentYaw, 0f);
        Vector3 dir = rot * Vector3.forward;
        transform.position = pivot - dir * distance;
        transform.rotation = rot;
    }

    public void InitializeOrbit()
    {
        var center = georeference.TransformEarthCenteredEarthFixedPositionToUnity(double3.zero);
        pivot = new Vector3((float)center.x, (float)center.y, (float)center.z);

        Vector3 dir = transform.position - pivot;
        distance = targetDistance = dir.magnitude;

        Vector3 right = transform.right;
        Vector3 forward = transform.forward;
        float yaw = Mathf.Atan2(-right.z, right.x);
        float ahead = forward.x * Mathf.Sin(yaw) + forward.z * Mathf.Cos(yaw);

        targetYaw = currentYaw = yaw * Mathf.Rad2Deg;
        targetPitch = currentPitch = Mathf.Atan2(-forward.y, ahead) * Mathf.Rad2Deg;
        inertia = Vector2.zero;
        dragging = false;
    }
}
