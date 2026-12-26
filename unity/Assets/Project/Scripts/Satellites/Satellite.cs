using System;
using System.Collections.Generic;
using Satellites.SGP.Propagation;
using Satellites.SGP.TLE;
using UnityEngine;
using UnityEngine.Serialization;

namespace Satellites
{
    public class Satellite : MonoBehaviour
    {
        public const int IssId = 25544;

        [FormerlySerializedAs("controller")] public SatelliteOrbit orbit;
        [FormerlySerializedAs("materialController")] public SatelliteModelController modelController;
        public Sgp4 OrbitPropagator;
        public Tle Tle;

        private static readonly HashSet<int> FamousIds = new() { 20580, 56217, 46984, 63147 };

        private static readonly Dictionary<int, string> FullNames = new()
        {
            { IssId, "International Space Station" },
            { 20580, "Hubble Space Telescope" },
            { 46984, "Sentinel-6 Michael Freilich" },
            { 56217, "Kepler-20" }
        };

        public int NoradId { get; private set; }
        public string Label { get; private set; }
        public bool IsISS => NoradId == IssId;

        public bool Init(Tle tle, SatelliteModelCatalog models)
        {
            Tle = tle;
            NoradId = (int)tle.NoradNumber;
            Label = name = $"{tle.NoradNumber} {tle.Name}";

            OrbitPropagator = new Sgp4(tle);
            orbit.Initialize(OrbitPropagator);

            return modelController.SetModel(models.ModelFor(NoradId, tle.Name), IsISS, IsISS || FamousIds.Contains(NoradId));
        }

        public bool Matches(string text) =>
            Label.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
            || FullNames.TryGetValue(NoradId, out string full) && full.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
