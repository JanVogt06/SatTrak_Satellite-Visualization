using System;
using Satellites.SGP.Propagation;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public class OrbitDiagram : MaskableGraphic
{
    private const float EarthRadius = 6371f;
    private const int Segments = 96;
    private const float Feather = 1.2f;

    [Header("Look")]
    public Color earthLit = new(0.30f, 0.55f, 0.98f);
    public Color earthDark = new(0.05f, 0.11f, 0.30f);
    public float lineWidth = 2f;
    public float dotRadius = 5f;

    private float _semiMajorAxis = 7000f;
    private float _eccentricity;
    private float _anomaly;

    public void Show(Orbit orbit, DateTime utc)
    {
        _semiMajorAxis = (float)orbit.SemiMajorAxis;
        _eccentricity = Mathf.Clamp((float)orbit.Eccentricity, 0f, 0.95f);

        double mean = (orbit.MeanAnomoly.Radians + orbit.MeanMotion * (utc - orbit.Epoch).TotalMinutes) % (2.0 * Math.PI);
        double eccentric = mean;
        for (int i = 0; i < 12; i++)
            eccentric -= (eccentric - _eccentricity * Math.Sin(eccentric) - mean) / (1.0 - _eccentricity * Math.Cos(eccentric));

        _anomaly = (float)eccentric;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();

        var area = rectTransform.rect;
        float semiMinorAxis = _semiMajorAxis * Mathf.Sqrt(1f - _eccentricity * _eccentricity);
        float focus = _semiMajorAxis * _eccentricity;
        float halfWidth = Mathf.Max(_semiMajorAxis, EarthRadius);
        float halfHeight = Mathf.Max(semiMinorAxis, EarthRadius);
        float margin = dotRadius * 2f;
        float scale = Mathf.Min((area.width * 0.5f - margin) / halfWidth, (area.height * 0.5f - margin) / halfHeight);

        var earth = area.center + new Vector2(focus * scale, 0f);
        float earthRadius = Mathf.Max(EarthRadius * scale, 3f);
        AddEarth(mesh, earth, earthRadius);

        Vector2 OnOrbit(float anomaly) => area.center + new Vector2(Mathf.Cos(anomaly) * _semiMajorAxis, Mathf.Sin(anomaly) * semiMinorAxis) * scale;

        AddOrbit(mesh, OnOrbit);

        var satellite = OnOrbit(_anomaly);
        AddDisc(mesh, satellite, dotRadius * 2.4f, Faded(0.28f), Faded(0f));
        AddDisc(mesh, satellite, dotRadius, Color.white * color.a, Color.white * color.a);
    }

    private Color Faded(float alpha) => new(color.r, color.g, color.b, color.a * alpha);

    private void AddEarth(VertexHelper mesh, Vector2 center, float radius)
    {
        AddDisc(mesh, center, radius * 1.14f, new Color(earthLit.r, earthLit.g, earthLit.b, 0.45f), new Color(earthLit.r, earthLit.g, earthLit.b, 0f));

        int first = mesh.currentVertCount;
        var towardsLight = new Vector2(-0.6f, 0.8f);
        mesh.AddVert(center + towardsLight * radius * 0.35f, Color.Lerp(earthDark, earthLit, 0.85f), Vector2.zero);
        for (int i = 0; i <= Segments; i++)
        {
            float angle = i * Mathf.PI * 2f / Segments;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var tone = Color.Lerp(earthDark, earthLit, Vector2.Dot(direction, towardsLight) * 0.5f + 0.5f);
            mesh.AddVert(center + direction * radius, tone, Vector2.zero);
            tone.a = 0f;
            mesh.AddVert(center + direction * (radius + Feather), tone, Vector2.zero);
            if (i == 0) continue;
            int at = first + 1 + i * 2;
            mesh.AddTriangle(first, at, at - 2);
            AddQuad(mesh, at - 2, at - 1, at, at + 1);
        }
    }

    private void AddOrbit(VertexHelper mesh, Func<float, Vector2> onOrbit)
    {
        int first = mesh.currentVertCount;
        float half = lineWidth * 0.5f;
        for (int i = 0; i <= Segments; i++)
        {
            float behind = i / (float)Segments;
            float angle = _anomaly - behind * Mathf.PI * 2f;
            var point = onOrbit(angle);
            var along = (onOrbit(angle + 0.01f) - onOrbit(angle - 0.01f)).normalized;
            var across = new Vector2(-along.y, along.x);
            var solid = Faded(Mathf.Lerp(1f, 0.28f, Mathf.Sqrt(behind)));
            var clear = Faded(0f);
            mesh.AddVert(point + across * (half + Feather), clear, Vector2.zero);
            mesh.AddVert(point + across * half, solid, Vector2.zero);
            mesh.AddVert(point - across * half, solid, Vector2.zero);
            mesh.AddVert(point - across * (half + Feather), clear, Vector2.zero);
            if (i == 0) continue;
            int at = first + i * 4;
            for (int k = 0; k < 3; k++) AddQuad(mesh, at - 4 + k, at - 3 + k, at + k, at + 1 + k);
        }
    }

    private static void AddDisc(VertexHelper mesh, Vector2 center, float radius, Color inner, Color outer)
    {
        const int sides = 40;
        int first = mesh.currentVertCount;
        mesh.AddVert(center, inner, Vector2.zero);
        for (int i = 0; i <= sides; i++)
        {
            float angle = i * Mathf.PI * 2f / sides;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            mesh.AddVert(center + direction * radius, outer, Vector2.zero);
            mesh.AddVert(center + direction * (radius + Feather), new Color(outer.r, outer.g, outer.b, 0f), Vector2.zero);
            if (i == 0) continue;
            int at = first + 1 + i * 2;
            mesh.AddTriangle(first, at, at - 2);
            AddQuad(mesh, at - 2, at - 1, at, at + 1);
        }
    }

    private static void AddQuad(VertexHelper mesh, int a, int b, int c, int d)
    {
        mesh.AddTriangle(a, b, c);
        mesh.AddTriangle(b, d, c);
    }
}
