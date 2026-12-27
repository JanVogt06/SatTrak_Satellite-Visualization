using System;
using System.Collections;
using System.Collections.Generic;
using Geo;
using Satellites.SGP.Exception;
using Satellites.SGP.Propagation;
using Unity.Mathematics;

namespace Satellites
{
    public struct SatellitePass
    {
        public Satellite Satellite;
        public DateTime Start;
        public DateTime Peak;
        public DateTime End;
        public double StartAzimuth;
        public double PeakAzimuth;
        public double EndAzimuth;
        public double PeakElevation;
    }

    public class PassFinder
    {
        public static readonly TimeSpan Span = TimeSpan.FromDays(5);

        private const double LowestElevation = 10.0;
        private const double LowestPeak = 15.0;
        private const double LowestPeakOfFaint = 45.0;
        private const double DarkSun = -6.0;
        private const double FineStepSeconds = 10.0;
        private const double LongestPassMinutes = 40.0;
        private const float BudgetSeconds = 0.003f;

        private static readonly string[] BrightNames = { "ISS (ZARYA)", "CSS (TIANHE)", "HST", "BLUEWALKER", "SPACEMOBILE" };

        private readonly double3 _place;
        private readonly double3 _east;
        private readonly double3 _up;
        private readonly double3 _north;
        private readonly double3 _direction;

        public List<SatellitePass> Passes { get; } = new();

        public PassFinder(double3 longitudeLatitudeHeight)
        {
            _place = Wgs84.LongitudeLatitudeHeightToEcef(longitudeLatitudeHeight);
            var frame = Wgs84.EastUpNorthToEcef(_place, longitudeLatitudeHeight, 1.0);
            _east = frame.c0.xyz;
            _up = frame.c1.xyz;
            _north = frame.c2.xyz;
            _direction = math.normalize(_place);
        }

        public static bool IsBright(Satellite satellite)
        {
            foreach (string name in BrightNames)
                if (satellite.Tle.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public IEnumerator Find(IReadOnlyList<Satellite> satellites, DateTime from)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var satellite in satellites)
            {
                var propagator = satellite.OrbitPropagator;
                double turnPerMinute = 2.0 * math.PI_DBL * (1.15 / propagator.Orbit.Period + 1.0 / 1436.0);
                var utc = from;

                while (utc < from + Span)
                {
                    if (clock.Elapsed.TotalSeconds > BudgetSeconds)
                    {
                        yield return null;
                        clock.Restart();
                    }

                    if (!TryLocate(ref propagator, utc, out var satelliteEcef)) break;

                    double distance = math.length(satelliteEcef);
                    double apart = math.acos(math.clamp(math.dot(satelliteEcef / distance, _direction), -1.0, 1.0));
                    double lowest = math.radians(LowestElevation);
                    double reach = math.acos(math.clamp(math.length(_place) / distance * math.cos(lowest), -1.0, 1.0)) - lowest;
                    if (apart > reach)
                    {
                        utc = utc.AddMinutes(math.max((apart - reach) / turnPerMinute, 0.2));
                        continue;
                    }

                    utc = Follow(satellite, ref propagator, utc).AddMinutes(10.0);
                }
            }

            Passes.Sort((a, b) => a.Start.CompareTo(b.Start));
        }

        private DateTime Follow(Satellite satellite, ref Sgp4 propagator, DateTime utc)
        {
            var pass = new SatellitePass { Satellite = satellite };
            double lowestPeak = satellite.IsStation ? LowestPeak : LowestPeakOfFaint;
            var last = utc.AddMinutes(LongestPassMinutes);
            bool seen = false;

            for (; utc < last; utc = utc.AddSeconds(FineStepSeconds))
            {
                if (!TryLocate(ref propagator, utc, out var ecef)) break;

                LookAt(ecef - _place, out double azimuth, out double elevation);
                if (elevation < LowestElevation) break;

                var sun = DayNightSystem.CalculateSunDirectionEcef(utc);
                bool dark = math.degrees(math.asin(math.dot(_up, sun))) < DarkSun;
                if (!dark || !IsSunlit(ecef, sun))
                {
                    if (seen) break;
                    continue;
                }

                if (!seen)
                {
                    seen = true;
                    pass.Start = utc;
                    pass.StartAzimuth = azimuth;
                }

                pass.End = utc;
                pass.EndAzimuth = azimuth;
                if (elevation <= pass.PeakElevation) continue;
                pass.PeakElevation = elevation;
                pass.PeakAzimuth = azimuth;
                pass.Peak = utc;
            }

            if (seen && pass.PeakElevation >= lowestPeak && pass.End > pass.Start) Passes.Add(pass);
            return utc;
        }

        private void LookAt(double3 path, out double azimuth, out double elevation)
        {
            var direction = math.normalize(path);
            elevation = math.degrees(math.asin(math.dot(direction, _up)));
            azimuth = (math.degrees(math.atan2(math.dot(direction, _east), math.dot(direction, _north))) + 360.0) % 360.0;
        }

        private static bool IsSunlit(double3 ecef, double3 sun)
        {
            double along = math.dot(ecef, sun);
            return along > 0.0 || math.lengthsq(ecef - sun * along) > Wgs84.SemiMajorAxis * Wgs84.SemiMajorAxis;
        }

        private static bool TryLocate(ref Sgp4 propagator, DateTime utc, out double3 ecef)
        {
            try
            {
                ecef = propagator.FindPosition(utc).ToEcef();
                return true;
            }
            catch (Exception e) when (e is SatellitePropagationException or DecayedException)
            {
                ecef = default;
                return false;
            }
        }
    }
}
