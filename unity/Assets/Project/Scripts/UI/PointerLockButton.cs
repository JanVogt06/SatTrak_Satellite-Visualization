using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class PointerLockButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void SatTrakLockPointerOnClick(int enabled);

    [DllImport("__Internal")]
    private static extern int SatTrakHasPointer();

    public static bool HasPointer => SatTrakHasPointer() != 0;
#else
    private static void SatTrakLockPointerOnClick(int enabled) { }

    public static bool HasPointer => Cursor.lockState == CursorLockMode.Locked;
#endif

    private Button _button;
    private bool _hovered;
    private bool _armed;

    private void Awake() => _button = GetComponent<Button>();

    public void OnPointerEnter(PointerEventData eventData) => _hovered = true;

    public void OnPointerExit(PointerEventData eventData) => _hovered = false;

    private void Update() => Arm(_hovered && _button.IsInteractable());

    private void OnDisable()
    {
        _hovered = false;
        Arm(false);
    }

    private void Arm(bool armed)
    {
        if (_armed == armed) return;
        _armed = armed;
        SatTrakLockPointerOnClick(armed ? 1 : 0);
    }
}
