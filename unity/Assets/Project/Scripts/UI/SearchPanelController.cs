using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Geo;
using Satellites;
using TMPro;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class SearchPanelController : MonoBehaviour
{
    private const float StartSliderPosition = 0.03f;
    private const float HighlightSliderPosition = 0.4f;
    private const float DegreesPerScreen = 160f;
    private const float LowestCameraRadius = 6480000f;

    [Header("UI References")]
    public GameObject panel;
    public Button openButton;
    public RectTransform contentParent;
    public GameObject rowPrefab;
    public Button firstPageButton;
    public Button prevPageButton;
    public Button nextPageButton;
    public Button lastPageButton;
    public TextMeshProUGUI pageLabel;
    public TextMeshProUGUI foundSatText;
    public TMP_InputField searchInputField;
    public TMP_Dropdown filterDropdown;

    [Header("External References")]
    public SatelliteManager satelliteManager;
    public ViewModeController zoomController;
    public Georeference georeference;
    public GameHudController hud;
    public PointerGestures gestures;

    [Header("Orbits")]
    public GridLayoutGroup trackedLayoutGroup;
    public GameObject SatelliteTrackPrefab;
    public GameObject SatelliteTrackList;
    public Button disableAllOrbitsButton;
    public Toggle OrbitToggle;
    public Toggle groundTrackToggle;

    [Header("Camera Distance")]
    public Slider zoomSlider;
    public float minDistance;
    public float maxDistance;

    [Header("Info Panel")]
    public GameObject infoPanel;
    public OrbitCard orbitCard;
    public GameObject famousInfoPanel;
    public TextMeshProUGUI famousInfoText;

    [SerializeField] private TextMeshProUGUI nameValue;
    [SerializeField] private TextMeshProUGUI epochValue;
    [SerializeField] private TextMeshProUGUI inclinationValue;
    [SerializeField] private TextMeshProUGUI raanValue;
    [SerializeField] private TextMeshProUGUI argPerigeeValue;
    [SerializeField] private TextMeshProUGUI meanAnomalyValue;
    [SerializeField] private TextMeshProUGUI eccentricityValue;
    [SerializeField] private TextMeshProUGUI meanMotionValue;
    [SerializeField] private TextMeshProUGUI semiMajorAxisValue;
    [SerializeField] private TextMeshProUGUI apogeeValue;
    [SerializeField] private TextMeshProUGUI perigeeValue;
    [SerializeField] private TextMeshProUGUI periodValue;
    [SerializeField] private TextMeshProUGUI bStarValue;

    private enum FilterMode
    {
        All,
        Famous,
        NameAscending,
        NameDescending,
        PerigeeAscending,
        PerigeeDescending
    }

    private class Track
    {
        public Satellite Satellite;
        public GameObject Entry;
        public Color Color;
        public GroundTrack Ground;

        public bool ShowsOrbit => Satellite.orbit.ShouldCalculateOrbit;
    }

    private static readonly Dictionary<int, string> InfoKeys = new()
    {
        { 25544, "ISS_Info" },
        { 20580, "HST_Info" },
        { 46984, "SENT6_Info" },
        { 56217, "KEPLER20_Info" },
        { 63147, "STARLINK_Info" }
    };

    private static readonly Color[] TrackColors =
    {
        new(0.35f, 0.67f, 1f),
        new(1f, 0.71f, 0.10f),
        new(0.46f, 0.88f, 0.60f),
        new(1f, 0.47f, 0.70f),
        new(0.71f, 0.58f, 1f),
        new(1f, 0.50f, 0.33f),
        new(0.38f, 0.90f, 0.90f),
        new(0.96f, 0.90f, 0.42f),
        new(0.88f, 0.90f, 0.96f)
    };

    private readonly List<Track> _tracks = new();
    private IReadOnlyList<Satellite> _satellites = Array.Empty<Satellite>();
    private PagedList<Satellite> _list;
    private FilterMode _filter = FilterMode.All;
    private Satellite _followed;
    private Coroutine _selection;
    private float _distance;
    private float _targetDistance;
    private float _distanceVelocity;
    private Vector2 _turn;
    private Vector2 _targetTurn;

    private void Awake()
    {
        _list = new PagedList<Satellite>(contentParent, rowPrefab, firstPageButton, prevPageButton, nextPageButton,
            lastPageButton, pageLabel, foundSatText,
            Describe, OnItemSelected);

        satelliteManager.OnSatellitesLoaded += OnSatellitesLoaded;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;

        panel.SetActive(false);
        infoPanel.SetActive(false);
        famousInfoPanel.SetActive(false);
        SatelliteTrackList.SetActive(false);

        zoomSlider.minValue = 0f;
        zoomSlider.maxValue = 1f;
        zoomSlider.wholeNumbers = false;
        ResetZoomSlider();
        zoomSlider.onValueChanged.AddListener(UpdateCameraDistance);
    }

    private void Start()
    {
        openButton.onClick.AddListener(OpenButtonPanel);
        groundTrackToggle.onValueChanged.AddListener(ToggleGroundTrack);
        disableAllOrbitsButton.onClick.AddListener(DisableAllOrbits);
        searchInputField.onValueChanged.AddListener(ApplySearch);
        filterDropdown.onValueChanged.AddListener(OnFilterChanged);

        StartCoroutine(FillFilterDropdown());
        ApplyFilter();
    }

    private void OnDestroy()
    {
        satelliteManager.OnSatellitesLoaded -= OnSatellitesLoaded;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    private static ListRow Describe(Satellite satellite)
    {
        var orbit = satellite.OrbitPropagator.Orbit;
        var orbitClass = OrbitClass.Of(orbit);
        return new ListRow
        {
            Title = satellite.Tle.Name,
            Detail = $"NORAD {satellite.NoradId} · {GameText.Number(orbit.Perigee, "N0")} km",
            Badge = orbitClass.Code,
            BadgeColor = orbitClass.Color
        };
    }

    private void OnSatellitesLoaded(List<Satellite> satellites)
    {
        _satellites = satellites;
        ApplyFilter();
    }

    private void OnLocaleChanged(Locale locale)
    {
        StartCoroutine(FillFilterDropdown());
        _list.Refresh();
        if (_followed != null) ShowSatelliteInfo(_followed);
    }

    private IEnumerator FillFilterDropdown() => GameText.Fill(filterDropdown,
        "gs.All", "gs.Famous", "gs.NameAsc", "gs.NameDesc", "gs.DistAsc", "gs.DistDesc");

    public void OpenButtonPanel()
    {
        bool open = !panel.activeSelf;
        panel.SetActive(open);
        openButton.GetComponent<HudButton>().Selected = open;

        if (open)
        {
            hud.groupPanel.Close();
            searchInputField.SetTextWithoutNotify(string.Empty);
            filterDropdown.SetValueWithoutNotify(0);
            _filter = FilterMode.All;
            ApplyFilter();
        }

        EventSystem.current.SetSelectedGameObject(null);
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

    private void OnFilterChanged(int index)
    {
        _filter = (FilterMode)index;
        searchInputField.SetTextWithoutNotify(string.Empty);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        _list.Show(_filter switch
        {
            FilterMode.Famous => _satellites.Where(s => InfoKeys.ContainsKey(s.NoradId)).ToList(),
            FilterMode.NameAscending => _satellites.OrderBy(s => s.Tle.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            FilterMode.NameDescending => _satellites.OrderByDescending(s => s.Tle.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            FilterMode.PerigeeAscending => _satellites.OrderBy(s => s.OrbitPropagator.Orbit.Perigee).ToList(),
            FilterMode.PerigeeDescending => _satellites.OrderByDescending(s => s.OrbitPropagator.Orbit.Perigee).ToList(),
            _ => _satellites
        });
    }

    private void ApplySearch(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            ApplyFilter();
            return;
        }

        _filter = FilterMode.All;
        filterDropdown.SetValueWithoutNotify(0);

        string text = query.Trim();
        _list.Show(_satellites.Where(s => s.Matches(text)).OrderByDescending(s => InfoKeys.ContainsKey(s.NoradId)).ToList());
    }

    public void OnItemSelected(Satellite satellite)
    {
        ClosePanel();
        CancelSelection();
        zoomController.StopLeaving();
        _selection = StartCoroutine(Follow(satellite));
    }

    private void CancelSelection()
    {
        if (_selection != null) StopCoroutine(_selection);
        _selection = null;
    }

    private IEnumerator Follow(Satellite satellite)
    {
        yield return zoomController.FadeToBlack();

        if (_followed != null) _followed.modelController.SetHighlight(false);
        _followed = satellite;
        satelliteManager.Followed = satellite;
        _turn = _targetTurn = Vector2.zero;

        var position = satellite.transform.position;
        georeference.longitudeLatitudeHeight = Wgs84.EcefToLongitudeLatitudeHeight(
            georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(position.x, position.y, position.z)));

        zoomController.FollowSatellite();
        ShowSatelliteInfo(satellite);
        ResetZoomSlider();
        _selection = null;
    }

    public void StopTracking()
    {
        CancelSelection();
        if (_followed != null) _followed.modelController.SetHighlight(false);
        if (_followed != null) satelliteManager.Followed = null;
        _followed = null;
        infoPanel.SetActive(false);
    }

    private void UpdateCameraDistance(float position)
    {
        _targetDistance = Mathf.Lerp(minDistance, maxDistance, position);
        if (_followed != null) _followed.modelController.SetHighlight(position >= HighlightSliderPosition);
    }

    private void ResetZoomSlider()
    {
        zoomSlider.SetValueWithoutNotify(StartSliderPosition);
        _distance = _targetDistance = Mathf.Lerp(minDistance, maxDistance, StartSliderPosition);
        _distanceVelocity = 0f;
    }

    private void ShowSatelliteInfo(Satellite satellite)
    {
        var orbit = satellite.OrbitPropagator.Orbit;

        ShowToggles();
        nameValue.text = satellite.Tle.Name;
        orbitCard.Show(satellite);
        epochValue.text = orbit.Epoch.ToString("yyyy-MM-dd HH:mm:ss");
        inclinationValue.text = GameText.Number(orbit.Inclination.Degrees, "F4") + "°";
        raanValue.text = GameText.Number(orbit.AscendingNode.Degrees, "F4") + "°";
        argPerigeeValue.text = GameText.Number(orbit.ArgumentPerigee.Degrees, "F4") + "°";
        meanAnomalyValue.text = GameText.Number(orbit.MeanAnomoly.Degrees, "F4") + "°";
        eccentricityValue.text = GameText.Number(orbit.Eccentricity, "F6");
        meanMotionValue.text = GameText.Number(orbit.MeanMotion, "F6") + " rad/min";
        semiMajorAxisValue.text = GameText.Number(orbit.SemiMajorAxis, "F2") + " km";
        apogeeValue.text = GameText.Number(orbit.Apogee, "F2") + " km";
        perigeeValue.text = GameText.Number(orbit.Perigee, "F2") + " km";
        periodValue.text = GameText.Number(orbit.Period, "F2") + " min";
        bStarValue.text = GameText.Number(orbit.BStar, "E2");

        bool famous = InfoKeys.TryGetValue(satellite.NoradId, out string key);
        if (famous) famousInfoText.text = "<line-height=1.25em>" + GameText.Get(key);
        famousInfoPanel.SetActive(famous);

        infoPanel.SetActive(true);
        hud.SetInfoCard(true);
    }

    private void ShowToggles()
    {
        var track = _followed != null ? FindTrack(_followed) : null;
        OrbitToggle.SetIsOnWithoutNotify(track is { ShowsOrbit: true });
        groundTrackToggle.SetIsOnWithoutNotify(track?.Ground != null);
    }

    public void ToggleOrbit(bool visible)
    {
        if (_followed == null) return;
        if (visible) ShowOrbit(_followed);
        else HideOrbit(_followed);
    }

    public bool ShowsOrbit(Satellite satellite) => FindTrack(satellite) is { ShowsOrbit: true };

    public void HideOrbit(Satellite satellite)
    {
        if (FindTrack(satellite) is not { } track) return;
        satellite.orbit.Hide();
        RemoveIfEmpty(track);
    }

    public void ShowOrbit(Satellite satellite)
    {
        var track = FindTrack(satellite) ?? AddTrack(satellite);
        satellite.orbit.Show(track.Color);
    }

    private void ToggleGroundTrack(bool visible)
    {
        if (_followed == null) return;

        var track = FindTrack(_followed);
        if (visible)
        {
            track ??= AddTrack(_followed);
            if (track.Ground == null) track.Ground = GroundTrack.Show(_followed, track.Color);
        }
        else if (track?.Ground != null)
        {
            Destroy(track.Ground.gameObject);
            track.Ground = null;
            RemoveIfEmpty(track);
        }
    }

    private Track FindTrack(Satellite satellite) => _tracks.Find(t => t.Satellite == satellite);

    private Track AddTrack(Satellite satellite)
    {
        if (_tracks.Count == TrackColors.Length) RemoveTrack(_tracks[0]);

        var color = TrackColors.First(c => _tracks.All(t => t.Color != c));
        var entry = Instantiate(SatelliteTrackPrefab, trackedLayoutGroup.transform);
        entry.name = satellite.Label;
        entry.GetComponentsInChildren<Image>().Single(child => child.CompareTag("Color")).color = color;
        entry.GetComponentInChildren<TMP_Text>().text = satellite.Tle.Name;

        var track = new Track { Satellite = satellite, Entry = entry, Color = color };
        _tracks.Add(track);
        SatelliteTrackList.SetActive(true);
        return track;
    }

    private void RemoveIfEmpty(Track track)
    {
        if (!track.ShowsOrbit && track.Ground == null) RemoveTrack(track);
    }

    private void RemoveTrack(Track track)
    {
        _tracks.Remove(track);
        Destroy(track.Entry);
        if (track.Ground != null) Destroy(track.Ground.gameObject);
        track.Satellite.orbit.Hide();
        SatelliteTrackList.SetActive(_tracks.Count > 0);
    }

    private void DisableAllOrbits()
    {
        while (_tracks.Count > 0) RemoveTrack(_tracks[^1]);
        ShowToggles();
        EventSystem.current.SetSelectedGameObject(null);
    }

    private void LateUpdate()
    {
        if (_followed == null) return;

        var satellite = _followed.transform.position;
        var center = georeference.TransformEarthCenteredEarthFixedPositionToUnity(double3.zero);
        var outward = (satellite - new Vector3((float)center.x, (float)center.y, (float)center.z)).normalized;

        if (gestures.Zoom != 1f)
            zoomSlider.value = Mathf.InverseLerp(minDistance, maxDistance, _targetDistance * gestures.Zoom);
        _targetTurn += (gestures.Turn + gestures.Move) * DegreesPerScreen;
        _targetTurn.y = Mathf.Clamp(_targetTurn.y, -110f, 110f);
        _turn = Vector2.Lerp(_turn, _targetTurn, 1f - Mathf.Exp(-9f * Time.deltaTime));

        _distance = Mathf.SmoothDamp(_distance, _targetDistance, ref _distanceVelocity, 0.25f);

        var up = Vector3.Cross(outward, Vector3.right);
        if (up.sqrMagnitude < 1e-6f) up = Vector3.Cross(outward, Vector3.forward);

        var view = Quaternion.LookRotation(-outward, up) * Quaternion.Euler(-_turn.y, _turn.x, 0f);
        var position = satellite - view * Vector3.forward * _distance;
        var middle = new Vector3((float)center.x, (float)center.y, (float)center.z);
        if ((position - middle).magnitude < LowestCameraRadius)
        {
            position = middle + (position - middle).normalized * LowestCameraRadius;
            view = Quaternion.LookRotation(satellite - position, view * Vector3.up);
        }

        zoomController.targetCamera.transform.SetPositionAndRotation(position, view);
    }
}
