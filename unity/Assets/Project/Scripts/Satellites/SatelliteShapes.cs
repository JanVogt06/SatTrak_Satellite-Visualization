using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Satellites
{
    public class SatelliteShapes
    {
        private const int Magic = 'S' | ('H' << 8) | ('P' << 16) | ('1' << 24);
        private const float PositionScale = 1f / (32767f * 0.9f);

        private readonly Dictionary<string, int> _models = new();
        private readonly List<Mesh> _meshes = new();

        public int DetailCount { get; }
        public int Count => _meshes.Count;

        public SatelliteShapes(byte[] data)
        {
            if (BitConverter.ToInt32(data, 0) != Magic)
                throw new InvalidOperationException("satellite shapes have an unexpected header");

            int modelCount = BitConverter.ToInt32(data, 4);
            DetailCount = BitConverter.ToInt32(data, 8);
            int cursor = 12;

            for (int model = 0; model < modelCount; model++)
            {
                int length = BitConverter.ToInt32(data, cursor);
                string name = Encoding.UTF8.GetString(data, cursor + 4, length);
                cursor += 4 + length;
                _models[name] = _meshes.Count;
                for (int detail = 0; detail < DetailCount; detail++) _meshes.Add(ReadMesh(data, ref cursor, name));
            }
        }

        public Mesh Mesh(int index) => _meshes[index];

        public int IndexOf(string modelFile)
        {
            if (string.IsNullOrEmpty(modelFile)) return 0;
            int start = modelFile.LastIndexOf('/') + 1;
            int end = modelFile.LastIndexOf('.');
            return _models.TryGetValue(modelFile.Substring(start, end - start), out int index) ? index : 0;
        }

        public void Release()
        {
            foreach (var mesh in _meshes) UnityEngine.Object.Destroy(mesh);
            _meshes.Clear();
        }

        private static Mesh ReadMesh(byte[] data, ref int cursor, string name)
        {
            int triangles = BitConverter.ToInt32(data, cursor);
            int positions = cursor + 4;
            int colours = positions + triangles * 18;
            cursor = colours + triangles * 3;

            var vertices = new Vector3[triangles * 3];
            var normals = new Vector3[triangles * 3];
            var colors = new Color32[triangles * 3];
            var indices = new int[triangles * 3];

            for (int i = 0; i < vertices.Length; i++)
            {
                int at = positions + i * 6;
                vertices[i] = new Vector3(BitConverter.ToInt16(data, at), BitConverter.ToInt16(data, at + 2),
                    BitConverter.ToInt16(data, at + 4)) * PositionScale;
                indices[i] = i;
                int colour = colours + i / 3 * 3;
                colors[i] = new Color32(data[colour], data[colour + 1], data[colour + 2], 255);
            }

            for (int i = 0; i < vertices.Length; i += 3)
            {
                var normal = Vector3.Cross(vertices[i + 1] - vertices[i], vertices[i + 2] - vertices[i]).normalized;
                normals[i] = normals[i + 1] = normals[i + 2] = normal;
            }

            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1.2f);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
