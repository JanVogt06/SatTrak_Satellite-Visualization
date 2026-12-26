using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Heatmap
{
    [BurstCompile]
    public struct HeatmapDensityJob : IJob
    {
        [ReadOnly] public NativeArray<float3> Vertices;
        [ReadOnly] public NativeArray<Vector3> Satellites;
        [ReadOnly] public NativeArray<bool> Visible;

        public float3 Center;
        public float InfluenceCosine;
        public float FullDensity;
        public int First;
        public int Step;

        public NativeArray<float3> Directions;
        public NativeArray<Color> Colors;

        public void Execute()
        {
            int count = 0;
            for (int i = 0; i < Satellites.Length; i++)
                if (Visible[i]) Directions[count++] = math.normalizesafe((float3)Satellites[i] - Center);

            for (int vertex = First; vertex < Vertices.Length; vertex += Step)
            {
                int near = 0;
                for (int i = 0; i < count; i++)
                    near += math.select(0, 1, math.dot(Vertices[vertex], Directions[i]) > InfluenceCosine);

                Colors[vertex] = Color.Lerp(Color.green, Color.red, near / FullDensity);
            }
        }
    }
}
