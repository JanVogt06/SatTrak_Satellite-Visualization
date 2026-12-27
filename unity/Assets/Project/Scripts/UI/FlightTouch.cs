using UnityEngine;
using UnityEngine.EventSystems;

public class FlightTouch : MonoBehaviour
{
    public RectTransform stick;
    public RectTransform knob;

    [Tooltip("Share of the screen width in which a finger steers the flight, the rest turns the view")]
    public float stickShare = 0.45f;

    public Vector2 Stick { get; private set; }
    public Vector2 Look { get; private set; }

    private RectTransform _area;
    private Vector2 _home;
    private Vector2 _center;
    private int _stickFinger = -1;
    private int _lookFinger = -1;
    private Vector2 _lastLook;

    private void Awake()
    {
        _area = (RectTransform)transform;
        _home = stick.anchoredPosition;
    }

    private void OnDisable() => Release();

    private void Update()
    {
        Look = Vector2.zero;
        bool steers = false;
        bool looks = false;

        for (int i = 0; i < Input.touchCount; i++)
        {
            var touch = Input.GetTouch(i);
            bool ended = touch.phase is TouchPhase.Ended or TouchPhase.Canceled;
            if (touch.phase == TouchPhase.Began && !EventSystem.current.IsPointerOverGameObject(touch.fingerId)) Begin(touch);
            if (ended) continue;

            if (touch.fingerId == _stickFinger)
            {
                steers = true;
                Steer(touch.position);
            }
            else if (touch.fingerId == _lookFinger)
            {
                looks = true;
                Look = (touch.position - _lastLook) / Screen.height;
                _lastLook = touch.position;
            }
        }

        if (!looks) _lookFinger = -1;
        if (!steers && _stickFinger >= 0) Release();
    }

    private void Begin(Touch touch)
    {
        if (touch.position.x < Screen.width * stickShare && _stickFinger < 0)
        {
            _stickFinger = touch.fingerId;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_area, touch.position, null, out _center);
            stick.localPosition = _center;
        }
        else if (_lookFinger < 0)
        {
            _lookFinger = touch.fingerId;
            _lastLook = touch.position;
        }
    }

    private void Steer(Vector2 position)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_area, position, null, out var point);
        float reach = stick.rect.width * 0.5f;
        Stick = Vector2.ClampMagnitude((point - _center) / reach, 1f);
        knob.anchoredPosition = Stick * reach;
    }

    private void Release()
    {
        _stickFinger = -1;
        Stick = Vector2.zero;
        knob.anchoredPosition = Vector2.zero;
        stick.anchoredPosition = _home;
    }
}
