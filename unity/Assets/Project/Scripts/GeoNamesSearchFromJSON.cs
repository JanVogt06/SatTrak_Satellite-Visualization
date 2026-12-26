using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Linq;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.Serialization;

public class GeoNamesSearchFromJSON : MonoBehaviour
{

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
    public int itemsPerPage = 20;

    [Tooltip("Camera distance in metres from the centre of a small town after the flight")]
    public float smallTownDistance = 2500f;

    [Tooltip("Camera distance in metres from the centre of a city of several millions after the flight")]
    public float largeCityDistance = 5000f;

    private int _currentPage = 0;
    private int _totalPages = 1;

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
    private List<LocationEntry> _filtered = new();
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
        _german = PlayerPrefs.GetInt("LocaleIndex", 0) == 1;

        _filtered = _allLocations;
        _totalPages = PageCount();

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
        StartCoroutine(PopulateFilterDropdown());
        ApplyModeFilter();
    }

    private int PageCount() => Mathf.Max(1, Mathf.CeilToInt((float)_filtered.Count / itemsPerPage));

    private List<LocationEntry> SortedByName() => _nameAsc ??= _allLocations
        .Select(l => (entry: l, key: CitySearch.Fold(l.DisplayName(_german)).TrimStart('\'', '-', ' ')))
        .OrderBy(l => l.key, StringComparer.Ordinal)
        .Select(l => l.entry)
        .ToList();

    private void Start()
    {
        panel.SetActive(false);
        openButton.onClick.AddListener(TogglePanel);

        nextPageButton.onClick.AddListener(() => ShowPage(_currentPage + 1));
        prevPageButton.onClick.AddListener(() => ShowPage(_currentPage - 1));
        firstPageButton.onClick.AddListener(() => ShowPage(0));
        lastPageButton.onClick.AddListener(() => ShowPage(_totalPages - 1));

        searchInputField.onValueChanged.AddListener(OnSearchChanged);

        StartCoroutine(PopulateFilterDropdown());
        filterDropdown.onValueChanged.AddListener(OnFilterChanged);

        ShowPage(0);
    }

    private static string L(string table, string key, params object[] args)
    {
        return args.Length == 0
            ? LocalizationSettings.StringDatabase.GetLocalizedString(table, key)
            : LocalizationSettings.StringDatabase.GetLocalizedString(table, key, args);
    }

    private IEnumerator PopulateFilterDropdown()
    {
        var opts = new List<TMP_Dropdown.OptionData>();

        foreach (string key in new[] { "gs.AllCitys", "gs.FamousCity", "gs.NameAsc", "gs.NameDesc" })
        {
            var op = LocalizationSettings.StringDatabase.GetLocalizedStringAsync("GameScene", key);
            yield return op;

            string label = op.Status == AsyncOperationStatus.Succeeded ? op.Result : null;
            opts.Add(new TMP_Dropdown.OptionData(string.IsNullOrEmpty(label) ? key : label));
        }

        filterDropdown.options = opts;
        filterDropdown.RefreshShownValue();
    }

    private void TogglePanel()
    {
        bool open = !panel.activeSelf;
        panel.SetActive(open);

        openButton.GetComponent<Image>().color =
            open ? new Color(1f, 0.7059f, 0f, 1f) : new Color(1f, 1f, 1f, 1f);

        if (open)
        {
            searchInputField.SetTextWithoutNotify(string.Empty);
            _mode = FilterMode.All;
            filterDropdown.SetValueWithoutNotify(0);

            _filtered = _allLocations;
            _totalPages = PageCount();
            UpdateFoundLabel();
            ShowPage(0);
        }
    }

    private void UpdateFoundLabel()
    {
        if (foundPlacesText != null)
            foundPlacesText.text = _filtered.Count.ToString();
    }

    private void OnFilterChanged(int index)
    {
        _mode = (FilterMode)index;
        searchInputField.SetTextWithoutNotify(string.Empty);
        ApplyModeFilter();
    }

    private void ShowPage(int index)
    {
        if (_filtered.Count == 0)
        {
            ClearRows();
            pageLabel.text = L("GameScene", "NoResults");
            prevPageButton.interactable =
            nextPageButton.interactable =
            firstPageButton.interactable =
            lastPageButton.interactable = false;
            return;
        }

        _currentPage = Mathf.Clamp(index, 0, _totalPages - 1);

        bool first = _currentPage == 0;
        bool last = _currentPage == _totalPages - 1;

        prevPageButton.interactable = !first;
        firstPageButton.interactable = !first;
        nextPageButton.interactable = !last;
        lastPageButton.interactable = !last;

        pageLabel.text = L("GameScene", "PageLabel", _currentPage + 1, _totalPages);

        ClearRows();

        int start = _currentPage * itemsPerPage;
        int end = Mathf.Min(start + itemsPerPage, _filtered.Count);

        for (int i = start; i < end; i++)
        {
            LocationEntry entry = _filtered[i];

            GameObject row = Instantiate(rowPrefab, contentParent);
            TextMeshProUGUI[] tmps = row.GetComponentsInChildren<TextMeshProUGUI>(true);

            tmps[0].text = entry.DisplayName(_german);
            tmps[1].text = entry.Region(_german);

            row.GetComponent<Button>().onClick.AddListener(() => OnItemSelected(entry));
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(contentParent);
    }

    private void ClearRows()
    {
        foreach (Transform child in contentParent)
            Destroy(child.gameObject);
    }

    public void ResetPanel()
    {
        searchInputField.SetTextWithoutNotify(string.Empty);
        _mode = FilterMode.All;
        filterDropdown.SetValueWithoutNotify(0);

        _filtered = _allLocations;
        _totalPages = PageCount();
        ShowPage(0);

        pageLabel.text = L("GameScene", "PageLabel", 1, _totalPages);
    }

    private void OnItemSelected(LocationEntry entry)
    {
        float size = Mathf.InverseLerp(4f, 6.7f, Mathf.Log10(Mathf.Max(entry.population, 1)));
        zoomController.FlyToPlace(entry.lon, entry.lat, entry.elevation,
            Mathf.Lerp(smallTownDistance, largeCityDistance, size),
            entry.DisplayName(_german), entry.Region(_german));

        panel.SetActive(false);
        openButton.GetComponent<Image>().color = new Color(1f, 1f, 1f, 1f);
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

        _filtered = CitySearch.Find(_allLocations, query);
        _totalPages = PageCount();
        UpdateFoundLabel();
        ShowPage(0);
    }

    private void ApplyModeFilter()
    {
        switch (_mode)
        {
            case FilterMode.All:
                _filtered = _allLocations;
                break;

            case FilterMode.Famous:
                _filtered = _famousList;
                break;

            case FilterMode.NameAscending:
                _filtered = SortedByName();
                break;

            case FilterMode.NameDescending:
                _filtered = Enumerable.Reverse(SortedByName()).ToList();
                break;
        }

        _totalPages = PageCount();
        UpdateFoundLabel();
        ShowPage(0);
    }

    public void CloseTheWindow()
    {
        panel.SetActive(false);

        openButton.GetComponent<Image>().color = new Color(1f, 1f, 1f, 1f);

        EventSystem.current.SetSelectedGameObject(null);
    }
}
