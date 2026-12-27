using System.Collections.Generic;
using System.Linq;
using Satellites;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class GroupPanel : MonoBehaviour
{
    public SatelliteManager satelliteManager;
    public GameHudController hud;
    public GameObject panel;
    public Button openButton;
    public Button closeButton;
    public Button allButton;
    public Toggle colorToggle;
    public RectTransform list;
    public GameObject rowPrefab;

    private readonly List<Toggle> _rows = new();
    private TMP_Text _allLabel;

    private bool AllShown => _rows.All(row => row.isOn);

    private void Awake()
    {
        _allLabel = allButton.GetComponentInChildren<TMP_Text>(true);
        openButton.onClick.AddListener(Toggle);
        closeButton.onClick.AddListener(Close);
        allButton.onClick.AddListener(SwitchAll);
        colorToggle.SetIsOnWithoutNotify(false);
        colorToggle.onValueChanged.AddListener(colored => satelliteManager.ColorGroups = colored);
        satelliteManager.OnSatellitesLoaded += OnSatellitesLoaded;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;

        for (int i = 0; i < SatelliteGroup.All.Length; i++) _rows.Add(CreateRow(i));
        panel.SetActive(false);
    }

    private void OnDestroy()
    {
        satelliteManager.OnSatellitesLoaded -= OnSatellitesLoaded;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    private void OnSatellitesLoaded(List<Satellite> satellites) => ShowTexts();

    private void OnLocaleChanged(Locale locale) => ShowTexts();

    private Toggle CreateRow(int group)
    {
        var row = Instantiate(rowPrefab, list).GetComponent<Toggle>();
        row.transform.Find("Dot").GetComponent<Image>().color = SatelliteGroup.All[group].Color;
        row.SetIsOnWithoutNotify(true);
        row.onValueChanged.AddListener(shown =>
        {
            satelliteManager.ShowGroup(group, shown);
            ShowAllLabel();
        });
        return row;
    }

    private void ShowTexts()
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            var texts = _rows[i].GetComponentsInChildren<TMP_Text>(true);
            texts[0].text = GameText.Get(SatelliteGroup.All[i].NameKey);
            texts[1].text = GameText.Number(satelliteManager.GroupSizes[i], "N0");
        }

        ShowAllLabel();
    }

    private void ShowAllLabel() => _allLabel.text = GameText.Get(AllShown ? "gs.none" : "gs.all");

    private void SwitchAll()
    {
        bool shown = !AllShown;
        foreach (var row in _rows) row.isOn = shown;
        EventSystem.current.SetSelectedGameObject(null);
    }

    private void Toggle()
    {
        bool open = !panel.activeSelf;
        if (open) hud.CloseSearch();
        SetOpen(open);
        if (open) ShowTexts();
        EventSystem.current.SetSelectedGameObject(null);
    }

    public void Close()
    {
        SetOpen(false);
        EventSystem.current.SetSelectedGameObject(null);
    }

    private void SetOpen(bool open)
    {
        panel.SetActive(open);
        openButton.GetComponent<HudButton>().Selected = open;
    }
}
