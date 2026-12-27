using UnityEngine;

[RequireComponent(typeof(CanvasGroup))]
public class SlidePanel : MonoBehaviour
{
    [Tooltip("Offset from the open position while closed")]
    public Vector2 closedOffset = new(0f, -40f);

    [Tooltip("Fade out while closed, otherwise the panel only moves")]
    public bool fades = true;

    [SerializeField] private bool _open = true;
    [SerializeField] private float _duration = 0.22f;

    private RectTransform _rect;
    private CanvasGroup _group;
    private Vector2 _openPosition;
    private float _amount;
    private bool _placed;

    public bool Open
    {
        get => _open;
        set => _open = value;
    }

    public float Amount => Mathf.SmoothStep(0f, 1f, _amount);

    private void Awake()
    {
        _rect = (RectTransform)transform;
        _group = GetComponent<CanvasGroup>();
        if (!_placed) _openPosition = _rect.anchoredPosition;
        _amount = _open ? 1f : 0f;
        Apply();
    }

    public void SetClosedOffset(Vector2 offset)
    {
        if (closedOffset == offset) return;
        closedOffset = offset;
        if (_rect != null) Apply();
    }

    public void MoveTo(Vector2 openPosition)
    {
        _placed = true;
        _openPosition = openPosition;
        if (_rect != null) Apply();
    }

    private void Update()
    {
        float target = _open ? 1f : 0f;
        if (Mathf.Approximately(_amount, target)) return;
        _amount = Mathf.MoveTowards(_amount, target, Time.unscaledDeltaTime / _duration);
        Apply();
    }

    private void Apply()
    {
        float eased = Amount;
        _rect.anchoredPosition = _openPosition + closedOffset * (1f - eased);
        if (!fades) return;
        _group.alpha = eased;
        _group.interactable = _open;
        _group.blocksRaycasts = _open;
    }

    public void Toggle() => Open = !Open;
}
