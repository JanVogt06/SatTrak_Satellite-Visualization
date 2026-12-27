using System;
using Satellites.SGP.Exception;
using Satellites.SGP.Propagation;
using Unity.Mathematics;
using UnityEngine;

namespace Satellites
{
    public class SatelliteOrbit : MonoBehaviour
    {
        private const int Points = 720;
        private const double ShortestMinutes = 180.0;

        private static readonly TimeSpan RefreshAfter = TimeSpan.FromSeconds(2);

        public TimeSlider.TimeSlider time;

        private Sgp4 _propagator;
        private Ribbon _line;
        private DateTime _drawnFrom;
        private double4x4 _drawnWith;

        public bool ShouldCalculateOrbit { get; private set; }

        private void Awake() => enabled = ShouldCalculateOrbit;

        public void Initialize(Sgp4 propagator) => _propagator = propagator;

        public void Show(Color color)
        {
            _line ??= new Ribbon($"Orbit {name}", Points, SatelliteManager.Instance.orbitMaterial);
            _line.Paint(color);
            _line.Visible = true;
            _drawnFrom = default;
            ShouldCalculateOrbit = enabled = true;
        }

        public void Hide()
        {
            if (_line != null) _line.Visible = false;
            ShouldCalculateOrbit = enabled = false;
        }

        private void Update()
        {
            var now = time.CurrentSimulatedTimeUtc;
            var ecefToLocal = SatelliteManager.Instance.georeference.ecefToLocalMatrix;
            if ((now - _drawnFrom).Duration() <= RefreshAfter && _drawnWith.Equals(ecefToLocal)) return;

            Draw(now, ecefToLocal);
            _drawnFrom = now;
            _drawnWith = ecefToLocal;
        }

        private void Draw(DateTime from, double4x4 ecefToLocal)
        {
            var step = TimeSpan.FromMinutes(Math.Max(_propagator.Orbit.Period, ShortestMinutes) / (Points - 1));
            int count = 0;
            try
            {
                for (; count < Points; count++)
                {
                    var ecef = _propagator.FindPosition(from + step * count).ToEcef();
                    _line.Place(count, math.mul(ecefToLocal, new double4(ecef, 1.0)).xyz.ToVector(), count / (Points - 1f));
                }
            }
            catch (Exception e) when (e is SatellitePropagationException or DecayedException)
            {
            }

            _line.Apply(count);
        }

        private void OnDestroy() => _line?.Destroy();
    }
}
