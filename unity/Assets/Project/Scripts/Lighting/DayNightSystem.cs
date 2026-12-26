using System;
using Geo;
using Unity.Mathematics;
using UnityEngine;
using TimeExtensions = Satellites.SGP.Util.TimeExtensions;

public class DayNightSystem : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Directional light acting as the sun")]
    public Light sunLight;

    [Tooltip("TimeSlider providing the current time")]
    public TimeSlider.TimeSlider timeSlider;

    [Tooltip("Georeference that maps earth fixed directions into the scene")]
    public Georeference georeference;

    [Header("Sun")]
    public float sunIntensity = 1.3f;
    public Color sunColor = new Color(1f, 0.95f, 0.8f);

    [Header("Ambient Light")]
    public Color dayAmbientColor = new Color(0.5f, 0.6f, 0.7f);
    public Color nightAmbientColor = new Color(0.05f, 0.05f, 0.1f);

    public Vector3 SunDirection { get; private set; } = Vector3.up;

    private void Start()
    {
        sunLight.intensity = sunIntensity;
        sunLight.color = sunColor;
    }

    private void Update()
    {
        var sun = math.normalize(georeference.TransformEarthCenteredEarthFixedDirectionToUnity(
            CalculateSunDirectionEcef(timeSlider.CurrentSimulatedTimeUtc)));
        SunDirection = new Vector3((float)sun.x, (float)sun.y, (float)sun.z);

        float day = Mathf.Clamp01((SunDirection.y + 0.2f) / 0.4f);
        RenderSettings.ambientLight = Color.Lerp(nightAmbientColor, dayAmbientColor, day);
    }

    private void OnDisable() => RenderSettings.ambientLight = dayAmbientColor;

    private static double3 CalculateSunDirectionEcef(DateTime utc)
    {
        double n = TimeExtensions.ToJulian(utc) - 2451545.0;

        double meanLongitude = math.radians(280.460 + 0.9856474 * n);
        double meanAnomaly = math.radians(357.528 + 0.9856003 * n);
        double eclipticLongitude = meanLongitude
                                   + math.radians(1.915) * math.sin(meanAnomaly)
                                   + math.radians(0.020) * math.sin(2.0 * meanAnomaly);
        double obliquity = math.radians(23.439 - 0.0000004 * n);

        var eci = new double3(
            math.cos(eclipticLongitude),
            math.cos(obliquity) * math.sin(eclipticLongitude),
            math.sin(obliquity) * math.sin(eclipticLongitude));

        math.sincos(TimeExtensions.ToGreenwichSiderealTime(utc), out var sinTheta, out var cosTheta);
        return new double3(
            cosTheta * eci.x + sinTheta * eci.y,
            -sinTheta * eci.x + cosTheta * eci.y,
            eci.z);
    }
}
