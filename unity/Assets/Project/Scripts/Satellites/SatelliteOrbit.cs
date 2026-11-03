using System;
using System.Collections.Generic;
using Geo;
using Unity.Mathematics;
using UnityEngine;
using Satellites.SGP;
using Satellites.SGP.Propagation;
using Satellites.SGP.TLE;
using UnityEngine.Serialization;

namespace Satellites
{
    public class SatelliteOrbit : MonoBehaviour
    {
        public bool ShouldCalculateOrbit { get; private set; }
        private Color _orbitColor;
        private Sgp4 _orbitPropagator;
        private LineRenderer _orbitRenderer;
        public TimeSlider.TimeSlider time;
        public List<Vector3> nextPositions;

        private void Awake()
        {
            enabled = false;
        }

        public void Initialize(Sgp4 propagator)
        {
            _orbitPropagator = propagator;
            enabled = false;
        }

        public void Update()
        {
            CalculateOrbit();
        }

        public void ToggleCalculateOrbit(bool calculateOrbit, Color? orbitColor = null)
        {
            ShouldCalculateOrbit = calculateOrbit;
            enabled = calculateOrbit;
            if (calculateOrbit)
                _orbitColor = orbitColor.Value;
            else if (_orbitRenderer)
                Destroy(_orbitRenderer);
        }

        private void CalculateOrbit()
        {
            CreateOrbitGo();

            var positions = CalculateNextPositions(TimeSpan.FromHours(12), TimeSpan.FromMinutes(1));

            _orbitRenderer.positionCount = positions.Count;
            _orbitRenderer.SetPositions(positions.ToArray());
        }

        private void CreateOrbitGo()
        {
            if (_orbitRenderer) return;
            _orbitRenderer = gameObject.AddComponent<LineRenderer>();

            _orbitRenderer.startWidth = 15000f;
            _orbitRenderer.endWidth = 15000f;
            _orbitRenderer.material = new Material(Shader.Find("Sprites/Default"));
            _orbitRenderer.startColor = _orbitColor;
            _orbitRenderer.endColor = _orbitColor;
        }

        private List<Vector3> CalculateNextPositions(TimeSpan until, TimeSpan stepSize)
        {
            var positions = new List<Vector3>();
            for (TimeSpan i = TimeSpan.Zero; i < until; i = i.Add(stepSize))
            {
                var ecef = _orbitPropagator.FindPosition(time.CurrentSimulatedTimeUtc.Add(i)).ToEcef();
                var position = math.mul(SatelliteManager.Instance.georeference.ecefToLocalMatrix,
                    new double4(ecef, 1.0)).xyz;
                positions.Add(position.ToVector());
            }

            nextPositions = positions;

            return positions;
        }
    }
}
