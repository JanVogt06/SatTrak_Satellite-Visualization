using Satellites;
using TMPro;
using Unity.Mathematics;
using UnityEngine;

public class SkyWatcher : MonoBehaviour
{
    private const double LeadSeconds = 12.0;

    public ViewModeController viewModeController;
    public GroundOrbitCamera groundCamera;
    public TimeSlider.TimeSlider time;
    public Camera viewCamera;

    [Tooltip("Height in metres above the ground from which the sky is watched")]
    public float height = 450f;

    [Tooltip("How fast the view follows the satellite")]
    public float following = 2.5f;

    [Tooltip("Degrees the view stays below the satellite, so the horizon gives a hold")]
    public float below = 8f;

    [Header("Marker")]
    public RectTransform marker;
    public TMP_Text markerText;

    private Satellite _satellite;
    private Canvas _canvas;
    private RectTransform _parent;
    private System.DateTime _end;
    private bool _follows;

    private void Awake()
    {
        _canvas = marker.GetComponentInParent<Canvas>(true).rootCanvas;
        _parent = (RectTransform)marker.parent;
        marker.gameObject.SetActive(false);
    }

    public void Watch(SatellitePass pass, double3 place)
    {
        _satellite = pass.Satellite;
        _end = pass.End;
        _follows = true;
        markerText.text = pass.Satellite.DisplayName;
        time.JumpTo(pass.Start.AddSeconds(-LeadSeconds));
        SatelliteManager.Instance.Followed = _satellite;

        double elevation = math.clamp(pass.PeakElevation * 0.4, 8.0, 30.0);
        viewModeController.LookIntoSky(new double3(place.x, place.y, place.z + height), pass.StartAzimuth, elevation);
    }

    public void Stop()
    {
        if (_satellite == null) return;
        if (SatelliteManager.Instance.Followed == _satellite) SatelliteManager.Instance.Followed = null;
        _satellite = null;
        marker.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (_satellite == null) return;

        if (!viewModeController.IsGroundMode && !viewModeController.IsFlying || time.CurrentSimulatedTimeUtc > _end.AddMinutes(2.0))
        {
            Stop();
            return;
        }

        if (groundCamera.Touched || viewModeController.freeFlyCameraScript.IsFlying) _follows = false;

        var view = viewCamera.transform;
        var path = _satellite.transform.position - view.position;
        bool above = path.y > 0f;
        if (_follows && above && !viewModeController.IsFlying)
        {
            float distance = new Vector2(path.x, path.z).magnitude;
            float pitch = -Mathf.Clamp(Mathf.Atan2(path.y, distance) * Mathf.Rad2Deg - below, 5f, 80f);
            var wanted = Quaternion.Euler(pitch, Mathf.Atan2(path.x, path.z) * Mathf.Rad2Deg, 0f);
            view.rotation = Quaternion.Slerp(view.rotation, wanted, 1f - Mathf.Exp(-following * Time.deltaTime));
            viewModeController.freeFlyCameraScript.SyncRotation();
        }

        var screen = viewCamera.WorldToScreenPoint(_satellite.transform.position);
        bool visible = above && screen.z > 0f && !viewModeController.IsFlying;
        marker.gameObject.SetActive(visible);
        if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(_parent, screen,
                _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera, out var point))
            marker.localPosition = point;
    }
}
