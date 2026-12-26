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
        [ReadOnly]public NativeArray<Sgp4> OrbitPropagator;
        [ReadOnly]public DateTime CurrentTime;
        [ReadOnly]public double4x4 EcefToLocalMatrix;
        [ReadOnly]public int Phase;
        [ReadOnly]public int Phases;
        public NativeArray<Vector3> Positions;
        public NativeArray<quaternion> Rotations;

        public void Execute(int index, TransformAccess transform)
        {
            if (index % Phases != Phase) return;

            double tsince = (CurrentTime - OrbitPropagator[index].Orbit.Epoch).TotalMinutes;
            Vector3 position;
            quaternion rotation = quaternion.identity;
            try
            {
                var eci = OrbitPropagator[index].FindPosition(tsince);
                var ecef = eci.ToEcef();
                position = (math.mul(EcefToLocalMatrix, new double4(ecef, 1.0)).xyz).ToVector();

                var up = (float3)math.normalize(math.mul(EcefToLocalMatrix, new double4(ecef, 0.0)).xyz);
                var flight = (float3)math.mul(EcefToLocalMatrix, new double4(eci.VelocityToEcef(), 0.0)).xyz;
                rotation = quaternion.LookRotationSafe(flight - up * math.dot(flight, up), up);
            }
            catch (Exception)
            {
                position = new Vector3(0, 0, 0);
            }

            Positions[index] = position;
            Rotations[index] = rotation;
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
