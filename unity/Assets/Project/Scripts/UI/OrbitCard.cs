using System;
using Geo;
using Satellites;
using Satellites.SGP.Exception;
using TMPro;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

public class OrbitCard : MonoBehaviour
{
    private const float RefreshSeconds = 0.2f;

    public TimeSlider.TimeSlider time;
    public OrbitDiagram diagram;

    [Header("Live values")]
    public TMP_Text altitudeText;
    public TMP_Text speedText;
    public TMP_Text placeText;

    [Header("Identity")]
    public TMP_Text numberText;
    public Image classBadge;
    public TMP_Text classText;

    private Satellite _satellite;
    private float _wait;

    public void Show(Satellite satellite)
    {
        _satellite = satellite;

        var orbitClass = OrbitClass.Of(satellite.OrbitPropagator.Orbit);
        numberText.text = $"NORAD {satellite.NoradId}";
        classText.text = $"{orbitClass.Code} · {GameText.Get(orbitClass.NameKey)}";
        classText.color = orbitClass.Color;
        classBadge.color = new Color(orbitClass.Color.r, orbitClass.Color.g, orbitClass.Color.b, 0.10f);
        diagram.color = orbitClass.Color;

        Refresh();
    }

    private void Update()
    {
        _wait -= Time.unscaledDeltaTime;
        if (_wait <= 0f && _satellite != null) Refresh();
    }

    private void Refresh()
    {
        _wait = RefreshSeconds;
        var utc = time.CurrentSimulatedTimeUtc;
        diagram.Show(_satellite.OrbitPropagator.Orbit, utc);

        try
        {
            var state = _satellite.OrbitPropagator.FindPosition(utc);
            var place = Wgs84.EcefToLongitudeLatitudeHeight(state.ToEcef());
            var v = state.Velocity;
            altitudeText.text = GameText.Digits(GameText.Number(place.z / 1000.0, "N0")) + " km";
            speedText.text = GameText.Digits(GameText.Number(math.length(new double3(v.X, v.Y, v.Z)), "F2")) + " km/s";
            placeText.text = Degrees(place.y, "gs.north", "gs.south") + "  " + Degrees(place.x, "gs.east", "gs.west");
        }
        catch (Exception e) when (e is SatellitePropagationException or DecayedException)
        {
            altitudeText.text = speedText.text = placeText.text = "–";
        }
    }

    private static string Degrees(double value, string positiveKey, string negativeKey) =>
        GameText.Digits(GameText.Number(Math.Abs(value), "F1")) + "° " + GameText.Get(value >= 0.0 ? positiveKey : negativeKey);
}
