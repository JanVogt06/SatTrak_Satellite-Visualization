using UnityEngine;
using System.Collections;
using Geo;
using Unity.Mathematics;
using UnityEngine.UI;

public class ViewModeController : MonoBehaviour
{
    public GlobeAnchor globeAnchor;

    public double3 spaceView = new double3(11.666985, 51.217959, 300);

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

    public PassPanel passPanel;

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

    [Tooltip("Seconds until the screen is black and until it is clear again")]
    public Vector2 fadeDuration = new Vector2(1f, 2f);

    [Tooltip("Seconds the screen stays black at a satellite while its surroundings load")]
    public float revealDelay = 1.5f;

    private float _fadeTarget;

    private bool insideSat;

    public Slider zoomSlider;

    [Header("Light")]
    public DayNightSystem dayNightSystem;

    [Tooltip("Direction of the light over the ground while day and night are switched off")]
    public Vector3 evenLight = new Vector3(50f, -30f, 0f);

    [Tooltip("Angles in degrees by which the light on a followed satellite differs from the view direction")]
    public Vector3 satelliteLight = new Vector3(25f, -30f, 0f);

    [Tooltip("Largest near clip distance in earth mode")]
    public float nearEarth = 1000f;

    [Tooltip("Near clip distance per metre above the ground in earth mode")]
    public float nearPerHeight = 0.1f;

    public float nearSpace = 100f;

    private void Start()
    {
        zoomSlider.gameObject.SetActive(false);

        spaceButton.interactable = false;
        SetOrigin(spaceView.x, spaceView.y);
        StartFlight(SpacePose(spaceView.x, spaceView.y), true, false);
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

    public void FlyToPlace(double longitude, double latitude, double elevation, float distance, string place, string region)
    {
        StopFollowing();
        _fadeTarget = 0f;

        var target = new double3(longitude, latitude, elevation);
        StartFlight(GlobePose.LookingAt(target, earthRotation.x, distance), false, true, target);
        if (placeLabel != null) placeLabel.Show(place, region, target);
        passPanel.SetPlace(target, place);
    }

    public void LookIntoSky(double3 longitudeLatitudeHeight, double azimuth, double elevation)
    {
        StartFlight(GlobePose.LookingFrom(longitudeLatitudeHeight, azimuth, elevation), false, true);
    }

    public void FollowSatellite()
    {
        StopRoutines();
        IsFlying = false;
        insideSat = true;
        if (terrain != null) terrain.Ahead = null;
        if (placeLabel != null) placeLabel.Hide();
        passPanel.Clear();

        targetCamera.fieldOfView = earthFov;
        freeFlyCameraScript.AllowFlying(false);
        zoomRoutine = StartCoroutine(RevealSatellite());
    }

    private IEnumerator RevealSatellite()
    {
        yield return new WaitForSeconds(revealDelay);

        zoomSlider.gameObject.SetActive(true);
        spaceButton.interactable = true;
        _fadeTarget = 0f;
        zoomRoutine = null;
    }

    private void StopFollowing()
    {
        StopRoutines();
        searchPanelController.StopTracking();
        zoomSlider.gameObject.SetActive(false);
        insideSat = false;
    }

    private void StopRoutines()
    {
        StopLeaving();
        if (zoomRoutine != null) StopCoroutine(zoomRoutine);
        zoomRoutine = null;
    }

    public void StopLeaving()
    {
        if (leaveSatelliteRoutine != null) StopCoroutine(leaveSatelliteRoutine);
        leaveSatelliteRoutine = null;
    }

    public void ZoomToSpace()
    {
        if (placeLabel != null) placeLabel.Hide();
        passPanel.Clear();

        spaceButton.interactable = false;
        freeFlyCameraScript.AllowFlying(false);

        if (insideSat)
        {
            StopRoutines();
            leaveSatelliteRoutine = StartCoroutine(LeaveSatellite());
            return;
        }

        StopFollowing();
        _fadeTarget = 0f;
        var here = globeAnchor.longitudeLatitudeHeight;
        StartFlight(SpacePose(here.x, here.y), true, true, new double3(here.x, spaceView.y, 0.0));
    }

    private IEnumerator LeaveSatellite()
    {
        yield return FadeToBlack();

        leaveSatelliteRoutine = null;
        StopFollowing();

        var here = globeAnchor.longitudeLatitudeHeight;
        SetOrigin(here.x, spaceView.y);
        StartFlight(SpacePose(here.x, here.y), true, false);
        _fadeTarget = 0f;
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
        freeFlyCameraScript.SyncRotation();
    }

    private void StartFlight(GlobePose target, bool space, bool animate, double3? origin = null)
    {
        if (zoomRoutine != null) StopCoroutine(zoomRoutine);
        zoomRoutine = StartCoroutine(Fly(target, space, animate, origin));
    }

    private IEnumerator Fly(GlobePose target, bool space, bool animate, double3? origin)
    {
        IsFlying = true;
        freeFlyCameraScript.AllowFlying(false);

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

        freeFlyCameraScript.SyncRotation();
        orbitController.InitializeOrbit();
        freeFlyCameraScript.AllowFlying(!space);
        spaceButton.interactable = !space;
    }

    private void LateUpdate()
    {
        ApplyNearClip(insideSat || IsSpaceMode);
        if (IsGroundMode) FollowWithOrigin();

        directionalLight.transform.rotation =
            insideSat ? targetCamera.transform.rotation * Quaternion.Euler(satelliteLight)
            : dayNightSystem.isActiveAndEnabled ? Quaternion.LookRotation(-dayNightSystem.SunDirection)
            : Quaternion.Euler(evenLight);

        var shade = fadePanel.color;
        if (shade.a == _fadeTarget) return;
        shade.a = Mathf.MoveTowards(shade.a, _fadeTarget, Time.deltaTime / (_fadeTarget > shade.a ? fadeDuration.x : fadeDuration.y));
        fadePanel.color = shade;
    }

    public IEnumerator FadeToBlack()
    {
        _fadeTarget = 1f;
        while (_fadeTarget == 1f && fadePanel.color.a < 1f) yield return null;
    }
}
