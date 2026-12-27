using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Selectable))]
public class HudButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private const float HoverScale = 1.12f;
    private const float HoverSpeed = 1.2f;

    [Tooltip("Icon and label, tinted by the state of the button")]
    public Graphic[] content;

    [Tooltip("Shown while the button is selected")]
    public Graphic marker;

    public Color normalColor = new(0.933f, 0.945f, 0.973f, 1f);
    public Color selectedColor = new(1f, 0.706f, 0f, 1f);
    public Color disabledColor = new(0.933f, 0.945f, 0.973f, 0.28f);

    private Selectable _selectable;
    private Toggle _toggle;
    private bool _selected;
    private bool _usable = true;
    private bool _hovered;

    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Apply();
        }
    }

    private void Awake()
    {
        _selectable = GetComponent<Selectable>();
        _toggle = _selectable as Toggle;
    }

    private void OnEnable() => Refresh();

    private void OnDisable()
    {
        _hovered = false;
        content[0].rectTransform.localScale = Vector3.one;
    }

    public void OnPointerEnter(PointerEventData eventData) => _hovered = true;

    public void OnPointerExit(PointerEventData eventData) => _hovered = false;

    private void LateUpdate()
    {
        bool usable = _selectable.IsInteractable();
        bool selected = _toggle != null ? _toggle.isOn : _selected;
        if (usable != _usable || selected != _selected) Refresh();

        var icon = content[0].rectTransform;
        float scale = _hovered && usable ? HoverScale : 1f;
        if (icon.localScale.x != scale)
            icon.localScale = Vector3.one * Mathf.MoveTowards(icon.localScale.x, scale, HoverSpeed * Time.unscaledDeltaTime);
    }

    private void Refresh()
    {
        _usable = _selectable.IsInteractable();
        if (_toggle != null) _selected = _toggle.isOn;
        Apply();
    }

    private void Apply()
    {
        Color color = !_usable ? disabledColor : _selected ? selectedColor : normalColor;
        foreach (var graphic in content) graphic.color = color;
        if (marker != null) marker.gameObject.SetActive(_selected && _usable);
    }
}
