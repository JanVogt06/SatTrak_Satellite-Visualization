using System;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(CanvasScaler))]
public class ResponsiveCanvas : MonoBehaviour
{
    [Serializable]
    public class Placement
    {
        public RectTransform target;
        public bool hidden;
        public Vector2 anchorMin;
        public Vector2 anchorMax;
        public Vector2 pivot;
        public Vector2 position;
        public Vector2 size;
        public float scale = 1f;
    }

    private enum Shape
    {
        Wide,
        Compact,
        Narrow
    }

    [Tooltip("Height of the canvas in units on a large screen")]
    public float height = 1080f;

    [Tooltip("Height of the canvas in units on a small screen held sideways")]
    public float compactHeight = 640f;

    [Tooltip("Width in units everything needs side by side")]
    public float neededWidth = 1340f;

    [Tooltip("Width of the canvas in units on a screen held upright")]
    public float narrowWidth = 700f;

    [Tooltip("Height in units everything needs one below the other on a screen held upright")]
    public float narrowHeight = 1000f;

    [Tooltip("Width to height ratio below which the upright layout is used")]
    public float narrowBelow = 1.05f;

    [Tooltip("Height of the window in points below which the screen counts as small")]
    public float smallBelow = 520f;

    public Placement[] compact;
    public Placement[] narrow;

    public static bool IsNarrow { get; private set; }
    public static bool IsCompact { get; private set; }

    private CanvasScaler _scaler;
    private Placement[] _wideOfCompact;
    private Placement[] _wideOfNarrow;
    private Shape _shape = Shape.Wide;
    private Vector2Int _screen;

    private void Awake()
    {
        _scaler = GetComponent<CanvasScaler>();
        _wideOfCompact = Array.ConvertAll(compact, Capture);
        _wideOfNarrow = Array.ConvertAll(narrow, Capture);
        Fit();
    }

    private void Update()
    {
        if (_screen.x != Screen.width || _screen.y != Screen.height) Fit();
    }

    private void Fit()
    {
        _screen = new Vector2Int(Screen.width, Screen.height);
        float aspect = Screen.width / (float)Mathf.Max(Screen.height, 1);
        float points = Screen.dpi > 0f ? Screen.height * 96f / Screen.dpi : Screen.height;
        bool small = Application.platform == RuntimePlatform.WebGLPlayer && points < smallBelow;
        var shape = aspect < narrowBelow ? Shape.Narrow : small ? Shape.Compact : Shape.Wide;

        float upright = Mathf.Max(narrowWidth, narrowHeight * aspect);
        _scaler.referenceResolution = shape == Shape.Narrow
            ? new Vector2(upright, upright / aspect)
            : new Vector2(1920f, Mathf.Max(shape == Shape.Compact ? compactHeight : height, neededWidth / aspect));
        _scaler.matchWidthOrHeight = shape == Shape.Narrow ? 0f : 1f;

        IsNarrow = shape == Shape.Narrow;
        IsCompact = shape == Shape.Compact;
        if (shape == _shape) return;

        if (_shape == Shape.Compact) Restore(compact, _wideOfCompact);
        if (_shape == Shape.Narrow) Restore(narrow, _wideOfNarrow);
        if (shape == Shape.Compact) Apply(compact);
        if (shape == Shape.Narrow) Apply(narrow);
        _shape = shape;
    }

    private static Placement Capture(Placement placement)
    {
        var target = placement.target;
        return new Placement
        {
            target = target,
            anchorMin = target.anchorMin,
            anchorMax = target.anchorMax,
            pivot = target.pivot,
            position = target.anchoredPosition,
            size = target.sizeDelta,
            scale = target.localScale.x
        };
    }

    private static void Restore(Placement[] left, Placement[] wide)
    {
        foreach (var placement in left)
            if (placement.hidden) placement.target.gameObject.SetActive(true);
        Apply(wide);
    }

    private static void Apply(Placement[] placements)
    {
        foreach (var placement in placements)
        {
            var target = placement.target;
            if (placement.hidden)
            {
                target.gameObject.SetActive(false);
                continue;
            }

            target.anchorMin = placement.anchorMin;
            target.anchorMax = placement.anchorMax;
            target.pivot = placement.pivot;
            target.sizeDelta = placement.size;
            target.localScale = Vector3.one * placement.scale;
            if (target.TryGetComponent<SlidePanel>(out var slide)) slide.MoveTo(placement.position);
            else target.anchoredPosition = placement.position;
        }
    }
}
