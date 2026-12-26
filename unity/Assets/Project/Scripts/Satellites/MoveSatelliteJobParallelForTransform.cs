using System;
using Geo;
using Satellites.SGP.Propagation;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;

namespace Satellites
{
    public struct MoveSatelliteJobParallelForTransform : IJobParallelForTransform
    {
        [ReadOnly] public NativeArray<Sgp4> OrbitPropagator;
        [ReadOnly] public DateTime CurrentTime;
        [ReadOnly] public double4x4 EcefToLocalMatrix;
        [ReadOnly] public int Phase;
        [ReadOnly] public int Phases;
        public NativeArray<Vector3> Positions;
        public NativeArray<Vector3> Velocities;

        public void Execute(int index, TransformAccess transform)
        {
            if (index % Phases != Phase) return;

            double tsince = (CurrentTime - OrbitPropagator[index].Orbit.Epoch).TotalMinutes;
            Vector3 position;
            try
            {
                var ecef = OrbitPropagator[index].FindPosition(tsince).ToEcef(out var velocity);
                position = (math.mul(EcefToLocalMatrix, new double4(ecef, 1.0)).xyz).ToVector();
                Velocities[index] = velocity;
            }
            catch (Exception)
            {
                position = EcefToLocalMatrix.c3.xyz.ToVector();
            }

            Positions[index] = position;
            transform.position = position;
        }
    }
}
