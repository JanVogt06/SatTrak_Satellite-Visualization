using System;
using Satellites.SGP.Exception;
using Satellites.SGP.Propagation;
using Unity.Mathematics;
using UnityEngine;

namespace Satellites
{
    public class SatelliteOrbit : MonoBehaviour
    {
        private const float LineWidth = 15000f;
        private const int Points = 720;

        private static readonly TimeSpan Step = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan RefreshAfter = TimeSpan.FromSeconds(20);
        private static readonly Vector3[] Positions = new Vector3[Points];
        private static Material _material;

        public TimeSlider.TimeSlider time;

        private Sgp4 _propagator;
        private LineRenderer _line;
        private DateTime _drawnFrom;
        private double4x4 _drawnWith;

        public bool ShouldCalculateOrbit { get; private set; }

        private void Awake() => enabled = ShouldCalculateOrbit;

        public void Initialize(Sgp4 propagator) => _propagator = propagator;

        public void Show(Color color)
        {
            if (_line == null) _line = CreateLine();
            _line.startColor = _line.endColor = color;
            _line.enabled = true;
            _drawnFrom = default;
            ShouldCalculateOrbit = enabled = true;
        }

        public void Hide()
        {
            if (_line != null) _line.enabled = false;
            ShouldCalculateOrbit = enabled = false;
        }

        private void Update()
        {
            var now = time.CurrentSimulatedTimeUtc;
            var ecefToLocal = SatelliteManager.Instance.georeference.ecefToLocalMatrix;

            if ((now - _drawnFrom).Duration() > RefreshAfter || !_drawnWith.Equals(ecefToLocal))
            {
                Draw(now, ecefToLocal);
                _drawnFrom = now;
                _drawnWith = ecefToLocal;
            }

            if (_line.positionCount > 0) _line.SetPosition(0, transform.position);
        }

        private void Draw(DateTime from, double4x4 ecefToLocal)
        {
            int count = 0;
            try
            {
                for (; count < Points; count++)
                {
                    var ecef = _propagator.FindPosition(from + Step * count).ToEcef();
                    Positions[count] = math.mul(ecefToLocal, new double4(ecef, 1.0)).xyz.ToVector();
                }
            }
            catch (Exception e) when (e is SatellitePropagationException or DecayedException)
            {
            }

            _line.positionCount = count;
            _line.SetPositions(Positions);
        }

        private LineRenderer CreateLine()
        {
            if (_material == null) _material = new Material(Shader.Find("Sprites/Default")) { name = "Orbit" };

            var line = gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = _material;
            line.startWidth = line.endWidth = LineWidth;
            return line;
        }
    }
}
