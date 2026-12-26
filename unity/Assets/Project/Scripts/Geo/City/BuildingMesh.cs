using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Geo.City
{
    public class BuildingMesh
    {
        private struct Vertex
        {
            public Vector3 Position;
            public uint Normal;
            public Color32 Color;
            public half2 Facade;
        }

        private const float FoundationDepth = 6f;
        private const float WindowSpacing = 2.8f;
        private const float MaxPitchedHeight = 16f;

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2)
        };

        private static readonly Color32[] Walls =
        {
            new(214, 203, 184, 255), new(226, 219, 206, 255), new(199, 186, 168, 255), new(188, 174, 158, 255),
            new(205, 196, 188, 255), new(178, 152, 132, 255), new(219, 208, 178, 255), new(196, 194, 190, 255)
        };

        private static readonly Color32[] TallWalls =
        {
            new(168, 176, 184, 255), new(148, 160, 172, 255), new(190, 190, 188, 255), new(176, 168, 156, 255),
            new(132, 146, 160, 255)
        };

        private static readonly Color32[] PitchedRoofs =
        {
            new(152, 84, 64, 0), new(136, 78, 62, 0), new(166, 98, 74, 0), new(104, 92, 88, 0), new(120, 72, 60, 0)
        };

        private static readonly Color32[] FlatRoofs =
        {
            new(142, 140, 136, 0), new(158, 154, 148, 0), new(124, 124, 124, 0), new(134, 126, 116, 0)
        };

        private readonly List<Vertex> _vertices = new();
        private readonly List<int> _indices = new();
        private readonly List<float2> _points = new();
        private readonly List<int> _triangles = new();
        private readonly Func<float2, float2> _toMetres;
        private readonly Func<float2, float> _groundHeight;

        public BuildingMesh(Func<float2, float2> toMetres, Func<float2, float> groundHeight)
        {
            _toMetres = toMetres;
            _groundHeight = groundHeight;
        }

        public bool IsEmpty => _indices.Count == 0;

        public void Add(List<List<float2>> polygon, float height, float minHeight, string colour, uint seed)
        {
            var outer = polygon[0];
            float lowest = float.PositiveInfinity;
            float ground = 0f;
            foreach (var point in outer)
            {
                float h = _groundHeight(point);
                lowest = math.min(lowest, h);
                ground += h;
            }
            ground /= outer.Count;

            var random = new Unity.Mathematics.Random(seed == 0 ? 1u : seed);
            bool tall = height > 38f;
            var wall = colour != null && ColorUtility.TryParseHtmlString(colour, out var parsed)
                ? (Color32)Muted(parsed)
                : tall ? TallWalls[random.NextInt(TallWalls.Length)] : Walls[random.NextInt(Walls.Length)];
            wall.a = 255;

            float top = ground + math.max(height, 2.5f);
            float bottom = minHeight > 0f ? ground + minHeight : lowest - FoundationDepth;
            float windowOffset = random.NextInt(0, 64) * WindowSpacing;

            bool pitched = minHeight <= 0f && height <= MaxPitchedHeight && polygon.Count == 1
                           && TryAddPitchedRoof(outer, top, wall, PitchedRoofs[random.NextInt(PitchedRoofs.Length)]);

            foreach (var ring in polygon)
                AddWalls(ring, bottom, top, ground, wall, windowOffset);

            if (!pitched) AddFlatRoof(polygon, top, FlatRoofs[random.NextInt(FlatRoofs.Length)]);
        }

        private static Color Muted(Color color)
        {
            Color.RGBToHSV(color, out float hue, out float saturation, out float value);
            return Color.HSVToRGB(hue, saturation * 0.4f, Mathf.Clamp(value, 0.3f, 0.85f));
        }

        private void AddWalls(List<float2> ring, float bottom, float top, float ground, Color32 color, float along)
        {
            for (int i = 0; i < ring.Count; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % ring.Count];
                if (IsTileEdge(a, b)) continue;

                var from = _toMetres(a);
                var to = _toMetres(b);
                float length = math.distance(from, to);
                if (length < 0.05f) continue;

                var direction = (to - from) / length;
                uint normal = Pack(new float3(-direction.y, 0f, direction.x));
                int start = _vertices.Count;
                AddVertex(from, bottom, normal, color, along, bottom - ground);
                AddVertex(to, bottom, normal, color, along + length, bottom - ground);
                AddVertex(to, top, normal, color, along + length, top - ground);
                AddVertex(from, top, normal, color, along, top - ground);
                AddQuad(start);
                along += length;
            }
        }

        private static bool IsTileEdge(float2 a, float2 b)
        {
            const float margin = 0.004f;
            return a.x == b.x && (a.x < -margin || a.x > 1f + margin)
                   || a.y == b.y && (a.y < -margin || a.y > 1f + margin);
        }

        private void AddFlatRoof(List<List<float2>> polygon, float top, Color32 color)
        {
            _points.Clear();
            _triangles.Clear();
            Polygon.Triangulate(polygon, _points, _triangles);

            uint up = Pack(new float3(0f, 1f, 0f));
            int start = _vertices.Count;
            foreach (var point in _points)
                AddVertex(_toMetres(point), top, up, color, 0f, 0f);
            foreach (int index in _triangles)
                _indices.Add(start + index);
        }

        private bool TryAddPitchedRoof(List<float2> ring, float eaves, Color32 wall, Color32 roof)
        {
            if (ring.Count != 4) return false;

            var p = new float2[4];
            for (int i = 0; i < 4; i++) p[i] = _toMetres(ring[i]);

            var first = p[1] - p[0];
            var second = p[2] - p[1];
            float lengthA = math.length(first);
            float lengthB = math.length(second);
            if (math.min(lengthA, lengthB) < 4f || math.min(lengthA, lengthB) > 18f) return false;
            if (math.abs(math.dot(first / lengthA, second / lengthB)) > 0.15f) return false;
            if (math.abs(math.distance(p[2], p[3]) - lengthA) > lengthA * 0.15f) return false;

            int s = lengthA >= lengthB ? 0 : 1;
            var a = p[s];
            var b = p[s + 1];
            var c = p[(s + 2) % 4];
            var d = p[(s + 3) % 4];
            float ridge = eaves + math.min(math.min(lengthA, lengthB) * 0.38f, 5f);
            var ridgeB = (b + c) * 0.5f;
            var ridgeA = (a + d) * 0.5f;

            AddRoofFace(a, b, ridgeB, ridgeA, eaves, ridge, roof);
            AddRoofFace(c, d, ridgeA, ridgeB, eaves, ridge, roof);
            AddGable(b, c, ridgeB, eaves, ridge, wall);
            AddGable(d, a, ridgeA, eaves, ridge, wall);
            return true;
        }

        private void AddRoofFace(float2 a, float2 b, float2 ridgeB, float2 ridgeA, float eaves, float ridge, Color32 color)
        {
            var low = new float3(a.x, eaves, a.y);
            var along = new float3(b.x, eaves, b.y) - low;
            var up = new float3(ridgeA.x, ridge, ridgeA.y) - low;
            uint normal = Pack(math.normalize(math.cross(up, along)) * (math.cross(up, along).y < 0f ? -1f : 1f));

            int start = _vertices.Count;
            AddVertex(a, eaves, normal, color, 0f, 0f);
            AddVertex(b, eaves, normal, color, 0f, 0f);
            AddVertex(ridgeB, ridge, normal, color, 0f, 0f);
            AddVertex(ridgeA, ridge, normal, color, 0f, 0f);
            AddQuad(start);
        }

        private void AddGable(float2 a, float2 b, float2 top, float eaves, float ridge, Color32 color)
        {
            var direction = math.normalize(b - a);
            uint normal = Pack(new float3(-direction.y, 0f, direction.x));
            color.a = 0;
            int start = _vertices.Count;
            AddVertex(a, eaves, normal, color, 0f, 0f);
            AddVertex(b, eaves, normal, color, 0f, 0f);
            AddVertex(top, ridge, normal, color, 0f, 0f);
            _indices.Add(start);
            _indices.Add(start + 1);
            _indices.Add(start + 2);
        }

        private void AddVertex(float2 position, float height, uint normal, Color32 color, float along, float up) =>
            _vertices.Add(new Vertex
            {
                Position = new Vector3(position.x, height, position.y),
                Normal = normal,
                Color = color,
                Facade = new half2(new float2(along, up))
            });

        private void AddQuad(int start)
        {
            _indices.Add(start);
            _indices.Add(start + 1);
            _indices.Add(start + 2);
            _indices.Add(start);
            _indices.Add(start + 2);
            _indices.Add(start + 3);
        }

        private static uint Pack(float3 n)
        {
            var v = (int3)math.round(math.clamp(n, -1f, 1f) * 127f);
            return (uint)(v.x & 0xFF) | (uint)(v.y & 0xFF) << 8 | (uint)(v.z & 0xFF) << 16;
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            const MeshUpdateFlags flags = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;

            using var vertices = new NativeArray<Vertex>(_vertices.ToArray(), Allocator.Temp);
            using var indices = new NativeArray<int>(_indices.ToArray(), Allocator.Temp);
            mesh.SetVertexBufferParams(vertices.Length, Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, 0, flags);
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, flags);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length), MeshUpdateFlags.DontValidateIndices);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
