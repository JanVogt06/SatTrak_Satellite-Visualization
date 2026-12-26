using Geo;
using TMPro;
using Unity.Mathematics;
using UnityEngine;

[RequireComponent(typeof(CanvasGroup))]
public class PlaceLabel : MonoBehaviour
{
    [Header("References")]
    public TextMeshProUGUI placeText;
    public TextMeshProUGUI regionText;
    public Camera viewCamera;
    public Georeference georeference;
    public ViewModeController viewModeController;

    [Header("Settings")]
    [Tooltip("Camera distance in metres beyond which the label disappears")]
    public float maxDistance = 150000f;

    [Tooltip("Height in metres above the ground the pin points at")]
    public float pinHeight = 60f;

    public float fadeSpeed = 3f;

    private RectTransform _rect;
    private RectTransform _parent;
    private Canvas _canvas;
    private CanvasGroup _group;
    private double3 _target;
    private bool _wanted;

    private void Awake()
    {
        _rect = (RectTransform)transform;
        _parent = (RectTransform)transform.parent;
        _canvas = GetComponentInParent<Canvas>().rootCanvas;
        _group = GetComponent<CanvasGroup>();
        _group.alpha = 0f;
    }

    public void Show(string place, string region, double3 longitudeLatitudeHeight)
    {
        placeText.text = place;
        regionText.text = region;
        _target = Wgs84.LongitudeLatitudeHeightToEcef(longitudeLatitudeHeight + new double3(0.0, 0.0, pinHeight));
        _wanted = true;
        _group.alpha = 0f;
    }

    public void Hide() => _wanted = false;

    private void LateUpdate()
    {
        var local = georeference.TransformEarthCenteredEarthFixedPositionToUnity(_target);
        var world = new Vector3((float)local.x, (float)local.y, (float)local.z);
        var screen = viewCamera.WorldToScreenPoint(world);

        bool visible = _wanted && !viewModeController.IsFlying && screen.z > 0f && screen.z < maxDistance;
        _group.alpha = Mathf.MoveTowards(_group.alpha, visible ? 1f : 0f, Time.deltaTime * fadeSpeed);
        if (_group.alpha <= 0f || screen.z <= 0f) return;

        var uiCamera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_parent, screen, uiCamera, out var point))
            _rect.localPosition = point;
    }
}
