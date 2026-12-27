using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Linq;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Serialization;

public class GeoNamesSearchFromJSON : MonoBehaviour
{

    public GroupPanel groupPanel;

    [Header("City Database")]
    [FormerlySerializedAs("geoJson")]
    public TextAsset cityDatabase;

    [Header("UI References")]
    public GameObject panel;
    public Button openButton;
    public RectTransform contentParent;
    public GameObject rowPrefab;
    public Button nextPageButton;
    public Button prevPageButton;
    public Button firstPageButton;
    public Button lastPageButton;
    public TextMeshProUGUI pageLabel;
    public TMP_InputField searchInputField;
    public TMP_Dropdown filterDropdown;

    [Header("External References")]
    public ViewModeController zoomController;

    [Header("Settings")]
    [Tooltip("Camera distance in metres from the centre of a small town after the flight")]
    public float smallTownDistance = 2500f;

    [Tooltip("Camera distance in metres from the centre of a city of several millions after the flight")]
    public float largeCityDistance = 5000f;

    public TextMeshProUGUI foundPlacesText;

    private List<LocationEntry> _nameAsc;
    private bool _german;

    private enum FilterMode
    {
        All,
        Famous,
        NameAscending,
        NameDescending
    }

    private List<LocationEntry> _allLocations = new();
    private PagedList<LocationEntry> _list;
    private List<LocationEntry> _famousList;

    private FilterMode _mode = FilterMode.All;

    private static readonly string[] _famous = {
    "London","Paris","Berlin","Madrid","Rome","Vienna","Warsaw","Prague","Budapest","Amsterdam",
    "Brussels","Athens","Stockholm","Copenhagen","Dublin","Lisbon","Oslo","Helsinki","Bucharest","Sofia",
    "Zagreb","Belgrade","Kyiv","Moscow","Jena",
    "New York City","Beijing","Tokyo","New Delhi","Cairo","Riyadh","Mexico City","Brasília",
    "Buenos Aires","Ottawa","Canberra","Pretoria","Nairobi","Jakarta","Seoul","Bangkok"
};

    private void Awake()
    {
        _allLocations = CityDatabase.Read(cityDatabase.bytes);
        _german = LanguageSetting.IsGerman;
        _list = new PagedList<LocationEntry>(contentParent, rowPrefab, firstPageButton, prevPageButton, nextPageButton,
            lastPageButton, pageLabel, foundPlacesText,
            place => new ListRow { Title = place.DisplayName(_german), Detail = place.Region(_german) }, OnItemSelected);

        _famousList = _famous
            .Select(name => _allLocations.FirstOrDefault(l => l.name == name))
            .Where(l => l != null)
            .ToList();

        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
    }

    private void OnDestroy() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;

    private void OnLocaleChanged(Locale locale)
    {
        _german = locale != null && locale.Identifier.Code.StartsWith("de");
        _nameAsc = null;
        FillFilterDropdown();
        ApplyModeFilter();
    }

    private List<LocationEntry> SortedByName() => _nameAsc ??= _allLocations
        .Select(l => (entry: l, key: CitySearch.Fold(l.DisplayName(_german)).TrimStart('\'', '-', ' ')))
        .OrderBy(l => l.key, StringComparer.Ordinal)
        .Select(l => l.entry)
        .ToList();

    private void Start()
    {
        panel.SetActive(false);
        openButton.onClick.AddListener(TogglePanel);

        searchInputField.onValueChanged.AddListener(OnSearchChanged);

        filterDropdown.onValueChanged.AddListener(OnFilterChanged);

        FillFilterDropdown();
        ApplyModeFilter();
    }

    private void FillFilterDropdown() =>
        StartCoroutine(GameText.Fill(filterDropdown, "gs.AllCitys", "gs.FamousCity", "gs.NameAsc", "gs.NameDesc"));

    private void TogglePanel()
    {
        bool open = !panel.activeSelf;
        panel.SetActive(open);

        openButton.GetComponent<HudButton>().Selected = open;
        EventSystem.current.SetSelectedGameObject(null);

        if (open)
        {
            groupPanel.Close();
            searchInputField.SetTextWithoutNotify(string.Empty);
            _mode = FilterMode.All;
            filterDropdown.SetValueWithoutNotify(0);
            ApplyModeFilter();
        }
    }

    private void OnFilterChanged(int index)
    {
        _mode = (FilterMode)index;
        searchInputField.SetTextWithoutNotify(string.Empty);
        ApplyModeFilter();
    }

    private void OnItemSelected(LocationEntry entry)
    {
        float size = Mathf.InverseLerp(4f, 6.7f, Mathf.Log10(Mathf.Max(entry.population, 1)));
        zoomController.FlyToPlace(entry.lon, entry.lat, entry.elevation,
            Mathf.Lerp(smallTownDistance, largeCityDistance, size),
            entry.DisplayName(_german), entry.Region(_german));

        ClosePanel();
    }

    private void OnSearchChanged(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            ApplyModeFilter();
            return;
        }

        if (_mode != FilterMode.All)
        {
            _mode = FilterMode.All;
            filterDropdown.SetValueWithoutNotify(0);
        }

        _list.Show(CitySearch.Find(_allLocations, query));
    }

    private void ApplyModeFilter()
    {
        _list.Show(_mode switch
        {
            FilterMode.Famous => _famousList,
            FilterMode.NameAscending => SortedByName(),
            FilterMode.NameDescending => Enumerable.Reverse(SortedByName()).ToList(),
            _ => _allLocations
        });
    }

    public void ClosePanel()
    {
        panel.SetActive(false);
        openButton.GetComponent<HudButton>().Selected = false;
    }

    public void CloseTheWindow()
    {
        ClosePanel();
        EventSystem.current.SetSelectedGameObject(null);
    }
}
