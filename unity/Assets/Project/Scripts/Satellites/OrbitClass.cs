using Satellites.SGP.Propagation;
using UnityEngine;

namespace Satellites
{
    public readonly struct OrbitClass
    {
        private const double LowLimit = 2000.0;
        private const double DayMinutes = 1436.0;

        public static readonly OrbitClass Low = new("LEO", "gs.orbitLow", new Color(0.49f, 0.77f, 1f));
        public static readonly OrbitClass Medium = new("MEO", "gs.orbitMedium", new Color(0.51f, 0.88f, 0.70f));
        public static readonly OrbitClass Geosynchronous = new("GEO", "gs.orbitGeo", new Color(0.78f, 0.65f, 1f));
        public static readonly OrbitClass Elliptical = new("HEO", "gs.orbitElliptical", new Color(1f, 0.60f, 0.52f));

        public readonly string Code;
        public readonly string NameKey;
        public readonly Color Color;

        private OrbitClass(string code, string nameKey, Color color)
        {
            Code = code;
            NameKey = nameKey;
            Color = color;
        }

        public static OrbitClass Of(Orbit orbit)
        {
            if (orbit.Eccentricity > 0.25) return Elliptical;
            if (orbit.Apogee < LowLimit) return Low;
            return System.Math.Abs(orbit.Period - DayMinutes) < 60.0 ? Geosynchronous : orbit.Period < DayMinutes ? Medium : Elliptical;
        }
    }
}
