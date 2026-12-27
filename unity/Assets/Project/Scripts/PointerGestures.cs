using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;

[DefaultExecutionOrder(-50)]
public class PointerGestures : MonoBehaviour
{
    [Tooltip("Share of the distance one step of a mouse wheel moves")]
    public float zoomStep = 0.1f;

    private const float LargestJump = 0.25f;

    public static bool UsesTouch { get; private set; }

    public Vector2 Turn { get; private set; }
    public Vector2 Move { get; private set; }
    public float Twist { get; private set; }
    public float Zoom { get; private set; } = 1f;
    public bool Pressed { get; private set; }
    public bool Glides { get; private set; }

    public bool Active => Pressed || Turn != Vector2.zero || Move != Vector2.zero || Twist != 0f || Zoom != 1f;

    private readonly float[] _page = new float[4];
    private Vector2 _lastMouse;
    private int _button = -1;
    private Vector2 _lastCenter;
    private Vector2 _lastSpread;
    private int _fingers;
    private bool _blocked;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void SatTrakReadGestures(float[] target);
#else
    private static void SatTrakReadGestures(float[] target)
    {
        target[0] = target[1] = 0f;
        target[2] = 1f;
        target[3] = Input.mouseScrollDelta.y;
    }
#endif

    private void Update()
    {
        Turn = Move = Vector2.zero;
        Twist = 0f;
        Zoom = 1f;
        Pressed = Glides = false;

        SatTrakReadGestures(_page);

        if (Input.touchCount > 0)
        {
            UsesTouch = true;
            _button = -1;
            ReadTouches();
            return;
        }

        _fingers = 0;
        _blocked = false;
        ReadMouse();
        if (Cursor.lockState != CursorLockMode.Locked && !IsOverInterface(-1)) ReadWheel();
    }

    private void ReadMouse()
    {
        for (int button = 0; button <= 2 && _button < 0; button++)
        {
            if (!Input.GetMouseButtonDown(button) || IsOverInterface(-1)) continue;
            UsesTouch = false;
            _button = button;
            _lastMouse = Input.mousePosition;
        }

        if (_button < 0) return;
        if (!Input.GetMouseButton(_button))
        {
            _button = -1;
            return;
        }

        var delta = ((Vector2)Input.mousePosition - _lastMouse) / Screen.height;
        _lastMouse = Input.mousePosition;
        Pressed = Glides = true;
        if (_button == 0) Turn = delta;
        else Move = delta;
    }

    private void ReadWheel()
    {
        Turn += new Vector2(_page[0], _page[1]);
        Zoom = _page[2] * Mathf.Pow(1f - zoomStep, Mathf.Clamp(_page[3], -3f, 3f));
    }

    private void ReadTouches()
    {
        for (int i = 0; i < Input.touchCount; i++)
        {
            var touch = Input.GetTouch(i);
            if (touch.phase == TouchPhase.Began && _fingers == 0 && IsOverInterface(touch.fingerId)) _blocked = true;
        }

        int fingers = Mathf.Min(Input.touchCount, 2);
        var first = Input.GetTouch(0).position;
        var second = fingers > 1 ? Input.GetTouch(1).position : first;
        var center = (first + second) * 0.5f / Screen.height;
        var spread = (second - first) / Screen.height;
        bool same = fingers == _fingers && (center - _lastCenter).magnitude < LargestJump;

        Pressed = !_blocked;
        Glides = fingers == 1;
        if (same && !_blocked)
        {
            if (fingers == 1) Turn = center - _lastCenter;
            else
            {
                Move = center - _lastCenter;
                Twist = Vector2.SignedAngle(_lastSpread, spread);
                if (spread.magnitude > 0.02f) Zoom = _lastSpread.magnitude / spread.magnitude;
            }
        }

        _fingers = fingers;
        _lastCenter = center;
        _lastSpread = spread;
    }

    private static bool IsOverInterface(int pointer) =>
        EventSystem.current != null && (pointer < 0 ? EventSystem.current.IsPointerOverGameObject() : EventSystem.current.IsPointerOverGameObject(pointer));
}
