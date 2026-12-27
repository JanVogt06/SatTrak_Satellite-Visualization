using System;
using Geo;
using Satellites.SGP.Exception;
using Satellites.SGP.Propagation;
using Unity.Mathematics;
using UnityEngine;

namespace Satellites
{
    public class GroundTrack : MonoBehaviour
    {
        private const int Points = 480;
        private const int RimPoints = 129;
        private const int FillRings = 16;
        private const double Height = 9000.0;

        private static readonly TimeSpan RefreshTrack = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan RefreshView = TimeSpan.FromSeconds(0.25);

        private Satellite _satellite;
        private Sgp4 _propagator;
        private Ribbon _track;
        private Ribbon _rim;
        private Mesh _fill;
        private MeshRenderer _fillRenderer;
        private readonly Vector3[] _fillVertices = new Vector3[RimPoints * (FillRings + 1)];
        private DateTime _trackFrom;
        private DateTime _viewFrom;
        private double4x4 _drawnWith;

        public static GroundTrack Show(Satellite satellite, Color color)
        {
            var track = new GameObject($"Ground track {satellite.name}").AddComponent<GroundTrack>();
            track.Initialize(satellite, color);
            return track;
        }

        private void Initialize(Satellite satellite, Color color)
        {
            _satellite = satellite;
            _propagator = satellite.OrbitPropagator;
            var manager = SatelliteManager.Instance;

            _fill = new Mesh { name = "Footprint" };
            _fill.MarkDynamic();
            _fill.vertices = _fillVertices;
            _fill.triangles = FillTriangles();
            _fillRenderer = Ribbon.CreateRenderer("Footprint", _fill, manager.footprintMaterial);
            Ribbon.Paint(_fillRenderer, color);

            _track = new Ribbon("Ground track", Points, manager.groundLineMaterial);
            _rim = new Ribbon("Footprint rim", RimPoints, manager.groundLineMaterial);
            _track.Paint(color);
            _rim.Paint(Color.Lerp(color, Color.white, 0.35f));
        }

        private void LateUpdate()
        {
            var now = _satellite.orbit.time.CurrentSimulatedTimeUtc;
            var ecefToLocal = SatelliteManager.Instance.georeference.ecefToLocalMatrix;
            bool moved = !_drawnWith.Equals(ecefToLocal);
            _drawnWith = ecefToLocal;

            try
            {
                if (moved || (now - _trackFrom).Duration() > RefreshTrack)
                {
                    _trackFrom = now;
                    DrawTrack(now);
                }

                if (moved || (now - _viewFrom).Duration() > RefreshView)
                {
                    _viewFrom = now;
                    DrawView(now);
                }
            }
            catch (Exception e) when (e is SatellitePropagationException or DecayedException)
            {
                _track.Apply(0);
                _rim.Apply(0);
            }
        }

        private void DrawTrack(DateTime now)
        {
            double period = _propagator.Orbit.Period;
            const double before = 0.5;
            const double after = 1.0;
            for (int i = 0; i < Points; i++)
            {
                double turns = i / (Points - 1.0) * (before + after) - before;
                var ecef = _propagator.FindPosition(now.AddMinutes(turns * period)).ToEcef();
                float faded = (float)(turns < 0.0 ? 0.55 - turns / before * 0.45 : turns / after * 0.6);
                _track.Place(i, Ground(math.normalize(ecef)), faded);
            }

            _track.Apply(Points);
        }

        private void DrawView(DateTime now)
        {
            var ecef = _propagator.FindPosition(now).ToEcef();
            var center = math.normalize(ecef);
            double angle = math.acos(math.clamp(Wgs84.SemiMajorAxis / math.length(ecef), -1.0, 1.0));
            var side = math.normalize(math.cross(center, math.abs(center.z) < 0.9 ? new double3(0, 0, 1) : new double3(1, 0, 0)));
            var other = math.cross(center, side);

            for (int ring = 0; ring <= FillRings; ring++)
            {
                math.sincos(angle * ring / FillRings, out var sin, out var cos);
                for (int i = 0; i < RimPoints; i++)
                {
                    math.sincos(i * 2.0 * math.PI_DBL / (RimPoints - 1), out var y, out var x);
                    var point = Ground(center * cos + (side * x + other * y) * sin);
                    _fillVertices[ring * RimPoints + i] = point;
                    if (ring == FillRings) _rim.Place(i, point, 0.3f);
                }
            }

            _rim.Apply(RimPoints);
            _fill.SetVertices(_fillVertices);
            _fill.bounds = new Bounds(Vector3.zero, Vector3.one * 1e9f);
        }

        private Vector3 Ground(double3 direction)
        {
            var place = Wgs84.EcefToLongitudeLatitudeHeight(direction * Wgs84.SemiMajorAxis);
            var ecef = Wgs84.LongitudeLatitudeHeightToEcef(new double3(place.x, place.y, Height));
            return math.mul(_drawnWith, new double4(ecef, 1.0)).xyz.ToVector();
        }

        private static int[] FillTriangles()
        {
            var triangles = new int[FillRings * (RimPoints - 1) * 6];
            int at = 0;
            for (int ring = 0; ring < FillRings; ring++)
            for (int i = 0; i < RimPoints - 1; i++)
            {
                int a = ring * RimPoints + i;
                int b = a + RimPoints;
                new[] { a, b, a + 1, a + 1, b, b + 1 }.CopyTo(triangles, at);
                at += 6;
            }

            return triangles;
        }

        private void OnDestroy()
        {
            _track.Destroy();
            _rim.Destroy();
            if (_fillRenderer != null) Destroy(_fillRenderer.gameObject);
            Destroy(_fill);
        }
    }
}
