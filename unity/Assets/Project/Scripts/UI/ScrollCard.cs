using UnityEngine;

[RequireComponent(typeof(RectTransform))]
public class ScrollCard : MonoBehaviour
{
    private const float Inset = 8f;

    public RectTransform content;
    public SlidePanel slide;
    public RectTransform tab;

    [Tooltip("Units kept free above and below the card")]
    public float margin = 212f;

    [Tooltip("Largest share of the screen height on a screen held upright")]
    public float narrowShare = 0.29f;

    private RectTransform _rect;
    private RectTransform _canvas;
    private Vector2 _tabPosition;
    private Vector2 _tabPivot;
    private Vector2 _closedOffset;

    private void Awake()
    {
        _rect = (RectTransform)transform;
        _canvas = (RectTransform)GetComponentInParent<Canvas>().rootCanvas.transform;
        _tabPosition = tab.anchoredPosition;
        _tabPivot = tab.pivot;
        _closedOffset = slide.closedOffset;
    }

    private void OnEnable() => LateUpdate();

    private void LateUpdate()
    {
        bool narrow = ResponsiveCanvas.IsNarrow;
        float width = narrow ? _canvas.rect.width - 48f : _closedOffset.x - 24f;
        float highest = narrow ? _canvas.rect.height * narrowShare : _canvas.rect.height - margin;
        var size = new Vector2(width, Mathf.Min(content.rect.height + Inset, highest));
        if (_rect.sizeDelta != size) _rect.sizeDelta = size;

        var pivot = new Vector2(1f, narrow ? 0f : 1f);
        if (_rect.pivot != pivot) _rect.anchorMin = _rect.anchorMax = _rect.pivot = pivot;

        slide.SetClosedOffset(narrow ? new Vector2(width + 24f, 0f) : _closedOffset);
        tab.pivot = narrow ? new Vector2(0f, 0f) : _tabPivot;
        tab.anchoredPosition = narrow
            ? new Vector2(Mathf.Lerp(-64f, 0f, slide.Amount), Mathf.Lerp(-56f, 8f, slide.Amount))
            : _tabPosition;
    }
}
