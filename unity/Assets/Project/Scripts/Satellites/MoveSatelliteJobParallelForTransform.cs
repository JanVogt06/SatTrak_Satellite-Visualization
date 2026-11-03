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
        [ReadOnly]public NativeArray<bool> DrawSphere;
        [ReadOnly]public float SphereScale;
        [ReadOnly]public int Phase;
        [ReadOnly]public int Phases;
        public NativeArray<Vector3> Positions;
        public NativeArray<Matrix4x4> SphereMatrices;

        public void Execute(int index, TransformAccess transform)
        {
            if (index % Phases != Phase) return;

            double tsince = (CurrentTime - OrbitPropagator[index].Orbit.Epoch).TotalMinutes;
            Vector3 position;
            try
            {
                var ecef = OrbitPropagator[index].FindPosition(tsince).ToEcef();
                position = (math.mul(EcefToLocalMatrix, new double4(ecef, 1.0)).xyz).ToVector();
            }
            catch (Exception e)
            {
                position = new Vector3(0, 0, 0);
            }

            Positions[index] = position;
            transform.position = position;
            SphereMatrices[index] = Matrix4x4.TRS(position, Quaternion.identity,
                Vector3.one * (DrawSphere[index] ? SphereScale : 0f));
        }
    }
}
