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

    [Header("Frame rate")]
    public GameObject showFpsObject;
    public TextMeshProUGUI fpsText;

    private const string PrefKey = "ShowFPS";
    private float _timer;
    private bool _searching;

    private void Awake()
    {
        showFpsObject.SetActive(PlayerPrefs.GetInt(PrefKey, 0) == 1);
    }

    private void Start()
    {
        Application.targetFrameRate = 240;
    }

    private void Update()
    {
        bool searching = satelliteSearch.panel.activeSelf || citySearch.panel.activeSelf;
        if (searching && !_searching) SetTimePanel(false);
        _searching = searching;
        orbitsCard.Open = !searching;

        _timer += Time.deltaTime;
        if (_timer < 0.2f) return;

        fpsText.text = $"{Mathf.RoundToInt(1f / Time.unscaledDeltaTime)} FPS";
        _timer = 0f;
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
