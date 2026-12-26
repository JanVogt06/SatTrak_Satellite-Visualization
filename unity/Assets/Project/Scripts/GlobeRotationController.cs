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

    private Transform currentTarget;

    void Start()
    {
        SetPivotToEarth();
    }

    void Update()
    {
        Camera cam = GetComponent<Camera>();
        bool spaceMode = cam.fieldOfView >= fovThreshold;
        freeFlyCamera.enabled = !spaceMode;
        if (!spaceMode || viewModeController.IsFlying)
            return;

        if (EventSystem.current.IsPointerOverGameObject())
        {
            dragging = false;
            inertia = Vector2.zero;
            return;
        }

        if (currentTarget != null)
            pivot = currentTarget.position;

        if (Input.GetMouseButtonDown(0))
        {
            dragging = true;
            lastMouse = Input.mousePosition;
            inertia = Vector2.zero;
        }

        float wheel = Mathf.Clamp(Input.mouseScrollDelta.y, -3f, 3f);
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

            inertia = delta / Time.deltaTime;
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

        currentYaw = Mathf.Lerp(currentYaw, targetYaw, smoothFactor * Time.deltaTime);
        currentPitch = Mathf.Lerp(currentPitch, targetPitch, smoothFactor * Time.deltaTime);

        Quaternion rot = Quaternion.Euler(currentPitch, currentYaw, 0f);
        Vector3 dir = rot * Vector3.forward;
        transform.position = pivot - dir * distance;
        transform.rotation = rot;
    }

    public void InitializeOrbit()
    {
        if (currentTarget != null)
            pivot = currentTarget.position;
        else
            UpdatePivotToEarth();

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

    private void UpdatePivotToEarth()
    {
        var u = georeference.TransformEarthCenteredEarthFixedPositionToUnity(new double3(0, 0, 0));
        pivot = new Vector3((float)u.x, (float)u.y, (float)u.z);
    }

    public void SetPivotToEarth()
    {
        currentTarget = null;
        UpdatePivotToEarth();
        InitializeOrbit();
    }

    public void SetPivotTo(Transform newPivot)
    {
        currentTarget = newPivot;
        InitializeOrbit();
    }
}
