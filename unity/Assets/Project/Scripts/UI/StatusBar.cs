using System;
using System.Collections.Generic;
using Satellites;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class StatusBar : MonoBehaviour
{
    private const double LiveTolerance = 2.0;

    public TimeSlider.TimeSlider time;
    public SatelliteManager satelliteManager;

    public Image dot;
    public TMP_Text stateText;
    public TMP_Text dateText;
    public TMP_Text clockText;
    public TMP_Text countText;
    public GameObject countDivider;

    public Color liveColor = new(0.36f, 0.89f, 0.60f);
    public Color changedColor = new(1f, 0.706f, 0f);

    private int _satellites;
    private int _shownSecond = -1;
    private float _shownSpeed = -1f;

    private bool IsLive => time.timeMultiplier == 1f
        && Math.Abs((time.CurrentSimulatedTime - DateTime.Now).TotalSeconds) < LiveTolerance;

    private void Awake()
    {
        satelliteManager.OnSatellitesLoaded += OnSatellitesLoaded;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        ShowCount();
    }

    private void OnDestroy()
    {
        satelliteManager.OnSatellitesLoaded -= OnSatellitesLoaded;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    private void OnSatellitesLoaded(List<Satellite> satellites)
    {
        _satellites = satellites.Count;
        ShowCount();
    }

    private void OnLocaleChanged(Locale locale)
    {
        _shownSecond = -1;
        ShowCount();
    }

    private void ShowCount()
    {
        bool loaded = _satellites > 0;
        countText.gameObject.SetActive(loaded);
        countDivider.SetActive(loaded);
        if (loaded) countText.text = GameText.Get("gs.satelliteCount", GameText.Number(_satellites, "N0"));
    }

    private void Update()
    {
        var pulse = dot.color;
        pulse.a = time.timeMultiplier == 0f ? 1f : 0.65f + 0.35f * Mathf.Cos(Time.unscaledTime * 3f);
        dot.color = pulse;

        var now = time.CurrentSimulatedTime;
        if (now.Second == _shownSecond && time.timeMultiplier == _shownSpeed) return;
        _shownSecond = now.Second;
        _shownSpeed = time.timeMultiplier;

        bool live = IsLive;
        var color = live ? liveColor : changedColor;
        dot.color = new Color(color.r, color.g, color.b, pulse.a);
        stateText.color = color;
        stateText.text = live ? GameText.Get("gs.live")
            : _shownSpeed == 0f ? GameText.Get("gs.paused")
            : _shownSpeed == 1f ? GameText.Get("gs.otherTime")
            : GameText.Number(_shownSpeed, "#,0.#") + "×";

        dateText.text = GameText.Digits(now.ToString("d", GameText.Culture));
        clockText.text = GameText.Digits(now.ToString("HH:mm:ss"));
    }
}
