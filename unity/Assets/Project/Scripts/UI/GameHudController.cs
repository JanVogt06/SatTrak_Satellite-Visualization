using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class GameHudController : MonoBehaviour
{
    [Header("Panels")]
    public SlidePanel dock;
    public SlidePanel openButton;
    public SlidePanel timePanel;
    public SlidePanel infoCard;
    public SlidePanel orbitsCard;

    [Header("Buttons")]
    public HudButton timeButton;
    public Image infoCardIcon;
    public Sprite closeInfoIcon;
    public Sprite openInfoIcon;

    [Header("Search")]
    public SearchPanelController satelliteSearch;
    public GeoNamesSearchFromJSON citySearch;
    public GroupPanel groupPanel;

    [Header("Frame rate")]
    public GameObject showFpsObject;
    public TextMeshProUGUI fpsText;

    private const string PrefKey = "ShowFPS";
    private float _measured;
    private int _frames;
    private bool _searching;
    private bool _dockMadeWay;

    private void Awake()
    {
        showFpsObject.SetActive(PlayerPrefs.GetInt(PrefKey, 0) == 1);
    }

    private void Start()
    {
        if (Application.platform != RuntimePlatform.WebGLPlayer)
            Application.targetFrameRate = 240;
    }

    private void Update()
    {
        bool searching = satelliteSearch.panel.activeSelf || citySearch.panel.activeSelf || groupPanel.panel.activeSelf;
        if (searching && !_searching) SetTimePanel(false);
        _searching = searching;
        orbitsCard.Open = !searching;
        MakeWay(searching && ResponsiveCanvas.IsCompact);

        if (!showFpsObject.activeSelf) return;

        _frames++;
        _measured += Time.unscaledDeltaTime;
        if (_measured < 0.5f) return;

        fpsText.text = $"{Mathf.RoundToInt(_frames / _measured)} FPS";
        _frames = 0;
        _measured = 0f;
    }

    private void MakeWay(bool away)
    {
        if (away == _dockMadeWay) return;
        _dockMadeWay = away;
        dock.Open = !away;
    }

    public void ToggleDock()
    {
        dock.Toggle();
        openButton.Open = !dock.Open;
        if (!dock.Open)
        {
            SetTimePanel(false);
            CloseSearch();
        }

        EventSystem.current.SetSelectedGameObject(null);
    }

    public void ToggleTimePanel()
    {
        SetTimePanel(!timePanel.Open);
        if (timePanel.Open) CloseSearch();
        EventSystem.current.SetSelectedGameObject(null);
    }

    public void ToggleInfoCard()
    {
        SetInfoCard(!infoCard.Open);
        EventSystem.current.SetSelectedGameObject(null);
    }

    public void SetInfoCard(bool open)
    {
        infoCard.Open = open;
        infoCardIcon.sprite = open ? closeInfoIcon : openInfoIcon;
    }

    public void CloseSearch()
    {
        satelliteSearch.ClosePanel();
        citySearch.ClosePanel();
        groupPanel.Close();
    }

    public void SwitchToMenu()
    {
        SceneSwitcher.Instance.SwitchScene("MainMenu");
    }

    private void SetTimePanel(bool open)
    {
        timePanel.Open = open;
        timeButton.Selected = open;
    }
}
