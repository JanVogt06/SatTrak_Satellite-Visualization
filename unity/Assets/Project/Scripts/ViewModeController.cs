using UnityEngine;
using System.Collections;
using Geo;
using Unity.Mathematics;
using UnityEngine.UI;
using Satellites;

public class ViewModeController : MonoBehaviour
{
    public GlobeAnchor globeAnchor;

    public double3 spaceView = new double3(11.666985, 51.217959, 300);

    public Vector3 spaceRotation = new Vector3(45f, 0f, 0f);
    public Vector3 earthRotation = new Vector3(25f, 0f, 0f);

    [Header("Flight")]
    [Tooltip("Seconds a flight takes, the second value for one to the other side of the globe")]
    public Vector2 flightDuration = new Vector2(4f, 6.5f);

    [Tooltip("Highest latitude the space view returns to, the orbit control cannot turn further")]
    public double maxSpaceLatitude = 75.0;

    public Geo.TerrainTiles terrain;

    [Tooltip("Distance in metres from the local origin after which it moves to the camera, keeps the horizon level")]
    public float originDistance = 30000f;

    [Tooltip("Names the place the camera has flown to")]
    public PlaceLabel placeLabel;

    [Header("FOV Transition")]
    public Camera targetCamera;
    public float earthFov = 60f;
    public float spaceFov = 80f;
    public GlobeRotationController orbitController;

    private Coroutine zoomRoutine;
    private Coroutine leaveSatelliteRoutine;

    public bool IsFlying { get; private set; }

    public bool IsGroundMode => !IsFlying && !insideSat && !IsSpaceMode;

    public bool IsSpaceMode => targetCamera.fieldOfView >= orbitController.fovThreshold;

    public Button spaceButton;

    public FreeFlyCamera freeFlyCameraScript;

    public Georeference georeference;

    public SearchPanelController searchPanelController;

    public Light directionalLight;

    [Header("Screen Fade")]
    public Image fadePanel;

    private bool insideSat;

    public Slider zoomSlider;

    [Header("Day/Night System")]
    public bool useDayNightSystem = true;

    private DayNightSystem dayNightSystem;

    [Tooltip("Angles in degrees by which the light on a followed satellite differs from the view direction")]
    public Vector3 satelliteLight = new Vector3(25f, -30f, 0f);

    [Tooltip("Largest near clip distance in earth mode")]
    public float nearEarth = 1000f;

    [Tooltip("Near clip distance per metre above the ground in earth mode")]
    public float nearPerHeight = 0.1f;

    public float nearSpace = 100f;

    public Sprite spaceButtonNormal;
    public Sprite spaceButtonDisabled;

    private void Start()
    {
        zoomSlider.gameObject.SetActive(false);

        insideSat = false;

        dayNightSystem = FindObjectOfType<DayNightSystem>();

        if (!useDayNightSystem || dayNightSystem == null)
        {
            directionalLight.transform.eulerAngles = new Vector3(45f, -30f, 0f);
            directionalLight.intensity = 1.3f;
        }

        spaceButton.interactable = false;
        spaceButton.GetComponent<Image>().sprite = spaceButtonDisabled;
        SetOrigin(spaceView.x, spaceView.y);
        StartFlight(SpacePose(spaceView.x, spaceView.y), true, false);
    }

    private void SetLightIntensity(float intensity)
    {
        if (!useDayNightSystem || dayNightSystem == null)
        {
            directionalLight.intensity = intensity;
        }
    }

    private void ApplyNearClip(bool space)
    {
        if (space)
        {
            targetCamera.nearClipPlane = nearSpace;
            return;
        }

        float height = terrain != null ? terrain.HeightAboveGround(targetCamera.transform.position) : nearEarth / nearPerHeight;
        targetCamera.nearClipPlane = Mathf.Clamp(height * nearPerHeight, 0.5f, nearEarth);
    }

    private void SetLightRotation(Quaternion rotation)
    {
        if (!useDayNightSystem || dayNightSystem == null)
        {
            directionalLight.transform.rotation = rotation;
        }
    }

    public void FlyToPlace(double longitude, double latitude, double elevation, float distance, string place, string region)
    {
        if (leaveSatelliteRoutine != null)
        {
            StopCoroutine(leaveSatelliteRoutine);
            leaveSatelliteRoutine = null;
        }

        if (insideSat)
        {
            searchPanelController.StopTracking();
            zoomSlider.gameObject.SetActive(false);
            insideSat = false;
        }

        if (fadePanel != null && fadePanel.color.a > 0f) StartCoroutine(FadeFromBlack());

        var target = new double3(longitude, latitude, elevation);
        StartFlight(GlobePose.LookingAt(target, earthRotation.x, distance), false, true, target);
        if (placeLabel != null) placeLabel.Show(place, region, target);
    }

    public void SnapToSatellit(Satellite view)
    {
        if (zoomRoutine != null) StopCoroutine(zoomRoutine);
        IsFlying = false;
        if (terrain != null) terrain.Ahead = null;
        if (placeLabel != null) placeLabel.Hide();

        zoomRoutine = StartCoroutine(ZoomToPositionSatellite(view, Quaternion.Euler(earthRotation), false));

        targetCamera.fieldOfView = 60f;
    }

    public void ZoomToSpace()
    {
        if (placeLabel != null) placeLabel.Hide();

        spaceButton.interactable = false;
        spaceButton.GetComponent<Image>().sprite = spaceButtonDisabled;
        SetCameraModeAbility(false);

        if (insideSat)
        {
            leaveSatelliteRoutine = StartCoroutine(LeaveSatellite());
            return;
        }

        var here = globeAnchor.longitudeLatitudeHeight;
        StartFlight(SpacePose(here.x, here.y), true, true, new double3(here.x, spaceView.y, 0.0));
    }

    private IEnumerator LeaveSatellite()
    {
        yield return FadeToBlack();

        searchPanelController.StopTracking();
        zoomSlider.gameObject.SetActive(false);
        insideSat = false;

        var here = globeAnchor.longitudeLatitudeHeight;
        SetOrigin(here.x, spaceView.y);
        StartFlight(SpacePose(here.x, here.y), true, false);

        leaveSatelliteRoutine = null;
        yield return FadeFromBlack();
    }

    private GlobePose SpacePose(double longitude, double latitude) => GlobePose.LookingAt(
        new double3(longitude, math.clamp(latitude, -maxSpaceLatitude, maxSpaceLatitude), 0.0), 90f, (float)spaceView.z);

    private void SetOrigin(double longitude, double latitude) =>
        georeference.longitudeLatitudeHeight = new double3(longitude, latitude, 0.0);

    private void FollowWithOrigin()
    {
        var position = transform.position;
        if (new Vector2(position.x, position.z).sqrMagnitude < originDistance * originDistance) return;

        var pose = GlobePose.Of(transform, georeference);
        var here = globeAnchor.longitudeLatitudeHeight;
        SetOrigin(here.x, here.y);
        transform.rotation = pose.Rotation(georeference);
        freeFlyCameraScript.SyncInitTransform();
    }

    private void StartFlight(GlobePose target, bool space, bool animate, double3? origin = null)
    {
        if (zoomRoutine != null) StopCoroutine(zoomRoutine);
        zoomRoutine = StartCoroutine(Fly(target, space, animate, origin));
    }

    private IEnumerator Fly(GlobePose target, bool space, bool animate, double3? origin)
    {
        IsFlying = true;
        SetCameraModeAbility(false);

        var flight = new GlobeFlight(GlobePose.Of(transform, georeference), target);
        float startFov = targetCamera.fieldOfView;
        float targetFov = space ? spaceFov : earthFov;
        float duration = Mathf.Lerp(flightDuration.x, flightDuration.y, (float)(flight.Angle / math.PI_DBL));
        float progress = 0f;
        if (terrain != null) terrain.Ahead = space ? null : target.Position;

        while (animate && progress < 1f)
        {
            progress += Mathf.Min(Time.deltaTime, 0.05f) / duration;

            if (origin.HasValue && progress >= 0.5f)
            {
                georeference.longitudeLatitudeHeight = origin.Value;
                origin = null;
            }

            flight.Apply(transform, globeAnchor, georeference, progress);
            targetCamera.fieldOfView = Mathf.SmoothStep(startFov, targetFov, progress);
            yield return null;
        }

        flight.Apply(transform, globeAnchor, georeference, 1.0);
        targetCamera.fieldOfView = targetFov;
        IsFlying = false;
        zoomRoutine = null;
        if (terrain != null) terrain.Ahead = null;

        freeFlyCameraScript.SyncInitTransform();
        orbitController.InitializeOrbit();
        SetLightIntensity(1.3f);
        SetLightRotation(Quaternion.Euler(space ? 90f : -90f, 0f, 0f));
        SetCameraModeAbility(!space);

        if (!space)
        {
            spaceButton.interactable = true;
            spaceButton.GetComponent<Image>().sprite = spaceButtonNormal;
        }
    }

    public IEnumerator ZoomToPositionSatellite(Satellite sat, Quaternion targetRotation, bool space)
    {
        yield return new WaitForSeconds(0.5f);

        if (sat == null) yield break;

        var satPos = sat.transform.position;
        globeAnchor.longitudeLatitudeHeight = Wgs84.EcefToLongitudeLatitudeHeight(
            georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(satPos.x, satPos.y, satPos.z)));
        transform.rotation = targetRotation;

        freeFlyCameraScript.SyncInitTransform();

        if (orbitController != null)
        {
            orbitController.InitializeOrbit();
        }

        SetLightIntensity(1.5f);
        insideSat = true;

        yield return new WaitForSeconds(1f);

        zoomSlider.gameObject.SetActive(true);

        searchPanelController.ResetZoomSlider();

        yield return FadeFromBlack();

        if (!space)
        {
            StartCoroutine(SpaceButton(space));
        }

        SetCameraModeAbility(false);
    }

    public IEnumerator SpaceButton(bool space)
    {
        yield return new WaitForSeconds(3f);

        spaceButton.interactable = true;
        spaceButton.GetComponent<Image>().sprite = spaceButtonNormal;
    }

    void LateUpdate()
    {
        ApplyNearClip(insideSat || IsSpaceMode);
        if (IsGroundMode) FollowWithOrigin();

        if (insideSat)
            directionalLight.transform.rotation = targetCamera.transform.rotation * Quaternion.Euler(satelliteLight);
        else if (useDayNightSystem && dayNightSystem != null)
            directionalLight.transform.rotation = Quaternion.LookRotation(-dayNightSystem.SunDirection);
    }

    public IEnumerator FadeToBlack()
    {
        if (fadePanel == null) yield break;
        float t = 0f;
        Color c = fadePanel.color;
        while (t < 1f)
        {
            t += Time.deltaTime / 1f;
            c.a = Mathf.Lerp(0f, 1f, t);
            fadePanel.color = c;
            yield return null;
        }
        c.a = 1f;
        fadePanel.color = c;
    }

    public IEnumerator FadeFromBlack()
    {
        if (fadePanel == null) yield break;
        float t = 0f;
        Color c = fadePanel.color;
        while (t < 1f)
        {
            t += Time.deltaTime / 2f;
            c.a = Mathf.Lerp(1f, 0f, t);
            fadePanel.color = c;
            yield return null;
        }
        c.a = 0f;
        fadePanel.color = c;
    }

    private void SetCameraModeAbility(bool allowed)
    {
        freeFlyCameraScript.cameraModeAllowed = allowed;
        if (allowed) freeFlyCameraScript.UpdateModeUI();
        else freeFlyCameraScript.ForceInspectorMode();
    }

}
