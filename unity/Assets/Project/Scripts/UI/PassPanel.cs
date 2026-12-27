using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Geo;
using Satellites;
using TMPro;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class PassPanel : MonoBehaviour
{
    private const int Rows = 8;
    private const float CountSeconds = 0.5f;
    private const string LineHeight = "<line-height=1.25em>";

    private static readonly string[] Winds =
        { "gs.windN", "gs.windNE", "gs.windE", "gs.windSE", "gs.windS", "gs.windSW", "gs.windW", "gs.windNW" };

    [Header("References")]
    public SatelliteManager satelliteManager;
    public TimeSlider.TimeSlider time;
    public Georeference georeference;
    public ViewModeController viewModeController;
    public SkyWatcher watcher;
    public SearchPanelController satelliteSearch;

    [Header("Card")]
    public GameObject card;
    public SlidePanel slide;
    public TMP_Text titleText;
    public TMP_Text countText;
    public TMP_Text hintText;
    public RectTransform list;
    public GameObject rowPrefab;
    public Image tabIcon;
    public Sprite closeIcon;
    public Sprite openIcon;

    private List<Satellite> _bright;
    private PassFinder _finder;
    private Coroutine _search;
    private DateTime _searchedFrom;
    private DateTime _shownUntil;
    private double3 _place;
    private string _name;
    private bool _hasPlace;
    private bool _searching;
    private float _countWait;
    private Satellite _watched;

    private void Awake()
    {
        satelliteManager.OnSatellitesLoaded += OnSatellitesLoaded;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        card.SetActive(false);
    }

    private void OnDestroy()
    {
        satelliteManager.OnSatellitesLoaded -= OnSatellitesLoaded;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    private void OnSatellitesLoaded(List<Satellite> satellites)
    {
        _bright = satellites.Where(PassFinder.IsBright).ToList();
        if (_hasPlace) Search();
    }

    private void OnLocaleChanged(Locale locale)
    {
        if (_hasPlace) ShowPasses();
    }

    public void SetPlace(double3 longitudeLatitudeHeight, string place)
    {
        _place = longitudeLatitudeHeight;
        _name = place;
        _hasPlace = true;
        Search();
    }

    public void Clear()
    {
        _hasPlace = false;
        ForgetWatched();
        watcher.Stop();
        if (_search != null) StopCoroutine(_search);
        _search = null;
        card.SetActive(false);
    }

    public void Toggle()
    {
        SetOpen(!slide.Open);
        UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
    }

    private void SetOpen(bool open)
    {
        slide.Open = open;
        tabIcon.sprite = open ? closeIcon : openIcon;
    }

    private void Search()
    {
        if (_bright == null) return;
        if (_search != null) StopCoroutine(_search);
        _search = StartCoroutine(FindPasses());
    }

    private IEnumerator FindPasses()
    {
        _searching = true;
        _searchedFrom = time.CurrentSimulatedTimeUtc;
        _finder = new PassFinder(_place);
        ShowPasses();
        yield return _finder.Find(_bright, _searchedFrom.AddMinutes(-1.0));
        _searching = false;
        _search = null;
        ShowPasses();
    }

    private void Update()
    {
        bool shown = _hasPlace && viewModeController.IsGroundMode;
        if (card.activeSelf != shown)
        {
            if (shown) SetOpen(!ResponsiveCanvas.IsNarrow);
            card.SetActive(shown);
        }

        if (!shown || _bright == null) return;

        var now = time.CurrentSimulatedTimeUtc;
        if (!_searching)
        {
            if (now < _searchedFrom.AddMinutes(-2.0) || now > _searchedFrom + PassFinder.Span * 0.5) Search();
            else if (now > _shownUntil) ShowPasses();
        }

        _countWait -= Time.unscaledDeltaTime;
        if (_countWait > 0f) return;
        _countWait = CountSeconds;
        ShowCount();
    }

    private void ShowCount()
    {
        var ecef = Wgs84.LongitudeLatitudeHeightToEcef(_place);
        var local = georeference.TransformEarthCenteredEarthFixedPositionToUnity(ecef);
        var center = georeference.TransformEarthCenteredEarthFixedPositionToUnity(double3.zero);
        var position = local.ToVector();
        var (above, high) = satelliteManager.CountAbove(position, (position - center.ToVector()).normalized);
        countText.text = LineHeight + GameText.Get("gs.aboveHorizon", GameText.Number(above, "N0"), GameText.Number(high, "N0"));
    }

    private void ShowPasses()
    {
        titleText.text = GameText.Get("gs.passesOver", _name);
        foreach (Transform row in list)
        {
            row.gameObject.SetActive(false);
            Destroy(row.gameObject);
        }

        var now = time.CurrentSimulatedTimeUtc;
        var next = _searching ? new List<SatellitePass>() : _finder.Passes.Where(p => p.End > now).Take(Rows).ToList();
        _shownUntil = next.Count > 0 ? next[0].End : DateTime.MaxValue;
        hintText.text = LineHeight + GameText.Get(_searching ? "gs.passesSearching" : next.Count == 0 ? "gs.passesNone" : "gs.passesHint");

        foreach (var pass in next)
        {
            var row = Instantiate(rowPrefab, list);
            var texts = row.GetComponentsInChildren<TextMeshProUGUI>(true);
            var start = pass.Start.ToLocalTime();
            texts[0].text = GameText.Digits(start.ToString("HH:mm"));
            texts[1].text = start.ToString("ddd d. MMM", GameText.Culture);
            texts[2].text = pass.Satellite.DisplayName;
            texts[3].text = GameText.Get("gs.passPath", Wind(pass.StartAzimuth), Wind(pass.EndAzimuth), Duration(pass));
            texts[4].text = GameText.Number(pass.PeakElevation, "F0") + "°";
            row.GetComponent<Button>().onClick.AddListener(() => Watch(pass));
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(list);
    }

    private void ForgetWatched()
    {
        if (_watched != null) satelliteSearch.HideOrbit(_watched);
        _watched = null;
    }

    private static string Duration(SatellitePass pass)
    {
        int seconds = (int)(pass.End - pass.Start).TotalSeconds;
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    private static string Wind(double azimuth) => GameText.Get(Winds[(int)math.round(azimuth / 45.0) % Winds.Length]);

    private void Watch(SatellitePass pass)
    {
        UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        ForgetWatched();
        if (!satelliteSearch.ShowsOrbit(pass.Satellite))
        {
            satelliteSearch.ShowOrbit(pass.Satellite);
            _watched = pass.Satellite;
        }

        watcher.Watch(pass, _place);
        if (ResponsiveCanvas.IsNarrow) SetOpen(false);
    }
}
