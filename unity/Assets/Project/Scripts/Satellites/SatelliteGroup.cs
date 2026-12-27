using System;
using System.Linq;
using UnityEngine;

namespace Satellites
{
    public class SatelliteGroup
    {
        public static readonly SatelliteGroup[] All =
        {
            new("gs.groupStations", new Color(1f, 0.42f, 0.66f),
                "ISS (", "CSS (", "PROGRESS", "SOYUZ", "CREW DRAGON", "CARGO DRAGON", "DRAGON", "SHENZHOU", "TIANZHOU", "CYGNUS", "HTV"),
            new("gs.groupStarlink", new Color(0.43f, 0.66f, 1f), "STARLINK"),
            new("gs.groupInternet", new Color(0.18f, 0.83f, 0.78f),
                "ONEWEB", "KUIPER", "QIANFAN", "HULIANWANG", "SPACEMOBILE", "BLUEWALKER"),
            new("gs.groupNavigation", new Color(0.50f, 0.90f, 0.48f),
                "NAVSTAR", "*GALILEO", "*GLONASS", "BEIDOU", "QZS", "IRNSS", "NVS-", "CENTISPACE"),
            new("gs.groupWeather", new Color(1f, 0.84f, 0.30f),
                "NOAA", "METEOR-M", "GOES", "*(GOES", "METEOSAT", "METOP", "HIMAWARI", "FENGYUN", "DMSP", "ELEKTRO", "ARCTICA", "ARKTIKA",
                "SUOMI", "TIANMU", "YUNYAO", "YUNHAI", "GEO-KOMPSAT", "INSAT-3D", "MTG", "TOMORROW", "FORMOSAT-7", "CYGFM", "CYGNSS"),
            new("gs.groupObservation", new Color(1f, 0.56f, 0.30f),
                "SENTINEL", "LANDSAT", "FLOCK", "SKYSAT", "PELICAN", "ICEYE", "CAPELLA", "UMBRA", "GAOFEN", "JILIN", "YAOGAN", "SUPERVIEW",
                "PLEIADES", "WORLDVIEW", "LEGION", "TERRA", "AQUA", "AURA", "CARTOSAT", "NUSAT", "HAIYANG", "ZIYUAN", "RESURS", "KANOPUS",
                "COSMO-SKYMED", "SAOCOM", "ALOS", "STRIX", "QPS", "GRUS", "GHGSAT", "IRIDE", "GLOBAL-", "RADARSAT", "TANDEM", "ENMAP", "PROBA",
                "SPOT", "KOMPSAT", "EARTHCARE", "SWOT", "ICESAT", "GRACE", "CRYOSAT", "SMOS", "SMAP", "OCO", "GPM", "TIANHUI", "HJ-",
                "NINGXIA", "PRISMA", "WILDFIRE", "GEOEYE", "RCM"),
            new("gs.groupGeostationary", new Color(0.73f, 0.60f, 1f)),
            new("gs.groupOthers", new Color(0.78f, 0.83f, 0.92f))
        };

        private const int Geostationary = 6;
        private const int Others = 7;

        public readonly string NameKey;
        public readonly Color Color;
        private readonly string[] _names;

        private SatelliteGroup(string nameKey, Color color, params string[] names)
        {
            NameKey = nameKey;
            Color = color;
            _names = names;
        }

        public static int IndexOf(Satellite satellite)
        {
            int named = Array.FindIndex(All, group => group._names.Any(satellite.Tle.Name.Fits));
            if (named >= 0) return named;
            return OrbitClass.Of(satellite.OrbitPropagator.Orbit).Code == OrbitClass.Geosynchronous.Code ? Geostationary : Others;
        }
    }

    internal static class SatelliteNames
    {
        public static bool Fits(this string name, string pattern) => pattern[0] == '*'
            ? name.IndexOf(pattern.Substring(1), StringComparison.OrdinalIgnoreCase) >= 0
            : name.StartsWith(pattern, StringComparison.OrdinalIgnoreCase);
    }
}
