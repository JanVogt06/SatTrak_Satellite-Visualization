using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Satellites
{
    [BurstCompile]
    public struct SelectSatelliteShapesJob : IJob
    {
        [ReadOnly] public NativeArray<Vector3> Positions;
        [ReadOnly] public NativeArray<Vector3> Velocities;
        [ReadOnly] public NativeArray<bool> Visible;
        [ReadOnly] public NativeArray<bool> Detailed;
        [ReadOnly] public NativeArray<int> Shapes;
        [ReadOnly] public NativeArray<float> Sizes;
        [ReadOnly] public NativeArray<int> Groups;
        [ReadOnly] public NativeArray<Vector4> GroupColors;
        [ReadOnly] public NativeArray<float4> FrustumPlanes;

        public float3x3 EcefToLocal;
        public float3 Camera;
        public float3 EarthCenter;
        public float EarthRadius;
        public float PixelsPerRadian;
        public float2 PixelRange;
        public float DetailPixels;
        public float SizeFactor;

        public NativeArray<int> Selected;
        public NativeArray<float> SelectedSizes;
        public NativeArray<int> Starts;
        public NativeArray<int> Counts;
        public NativeArray<Matrix4x4> Matrices;
        public NativeArray<Vector4> Tints;

        public void Execute()
        {
            for (int i = 0; i < Counts.Length; i++) Counts[i] = 0;

            for (int i = 0; i < Positions.Length; i++)
            {
                Selected[i] = -1;
                if (!Visible[i] || Detailed[i]) continue;

                float3 position = Positions[i];
                float distance = math.distance(position, Camera);
                float size = Sizes[i] * SizeFactor;
                float metresPerPixel = distance / PixelsPerRadian;
                size = math.clamp(size, PixelRange.x * metresPerPixel, PixelRange.y * metresPerPixel);
                if (!InView(position, size + distance * 0.03f) || BehindEarth(position)) continue;

                int shape = Shapes[i] + (size > DetailPixels * metresPerPixel ? 0 : 1);
                Selected[i] = shape;
                SelectedSizes[i] = size;
                Counts[shape]++;
            }

            int start = 0;
            for (int i = 0; i < Counts.Length; i++)
            {
                Starts[i] = start;
                start += Counts[i];
                Counts[i] = 0;
            }

            for (int i = 0; i < Positions.Length; i++)
            {
                int shape = Selected[i];
                if (shape < 0) continue;
                int place = Starts[shape] + Counts[shape]++;
                Tints[place] = GroupColors[Groups[i]];
                Matrices[place] =
                    float4x4.TRS(Positions[i], Rotation(Positions[i], Velocities[i], EarthCenter, EcefToLocal), SelectedSizes[i]);
            }
        }

        public static quaternion Rotation(float3 position, float3 velocity, float3 earthCenter, float3x3 ecefToLocal)
        {
            float3 up = math.normalizesafe(position - earthCenter, math.up());
            float3 flight = math.mul(ecefToLocal, velocity);
            return quaternion.LookRotationSafe(flight - up * math.dot(flight, up), up);
        }

        private bool InView(float3 position, float radius)
        {
            for (int i = 0; i < FrustumPlanes.Length; i++)
                if (math.dot(FrustumPlanes[i], new float4(position, 1f)) < -radius) return false;
            return true;
        }

        private bool BehindEarth(float3 position)
        {
            float3 path = position - Camera;
            float3 toCenter = EarthCenter - Camera;
            float along = math.dot(toCenter, path) / math.lengthsq(path);
            if (along <= 0f || along >= 1f) return false;
            return math.lengthsq(toCenter - path * along) < EarthRadius * EarthRadius;
        }
    }
}
