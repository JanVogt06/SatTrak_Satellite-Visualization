using System.Collections.Generic;
using UnityEngine;

public static class Primitives
{
    private static readonly Dictionary<int, Mesh> Spheres = new();
    private static Mesh _quad;

    public static GameObject Sphere(string name, int segments = 16) => Create(name, SphereMesh(segments));

    public static Mesh SphereMesh(int segments = 16)
    {
        if (!Spheres.TryGetValue(segments, out var mesh) || mesh == null)
        {
            mesh = BuildSphere(segments);
            Spheres[segments] = mesh;
        }

        return mesh;
    }

    public static GameObject Quad(string name)
    {
        if (_quad == null)
        {
            _quad = new Mesh
            {
                name = "Quad",
                vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
                },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
                triangles = new[] { 0, 2, 1, 2, 3, 1 }
            };
            _quad.RecalculateNormals();
        }

        return Create(name, _quad);
    }

    private static GameObject Create(string name, Mesh mesh)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        return go;
    }

    private static Mesh BuildSphere(int segments)
    {
        int rings = Mathf.Max(segments / 2, 2);
        int columns = segments + 1;
        var vertices = new Vector3[(rings + 1) * columns];
        var normals = new Vector3[vertices.Length];
        var uvs = new Vector2[vertices.Length];

        for (int r = 0; r <= rings; r++)
        {
            float v = r / (float)rings;
            float polar = v * Mathf.PI;
            for (int c = 0; c < columns; c++)
            {
                float u = c / (float)segments;
                float azimuth = u * Mathf.PI * 2f;
                var n = new Vector3(Mathf.Sin(polar) * Mathf.Cos(azimuth), Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(azimuth));
                int i = r * columns + c;
                vertices[i] = n * 0.5f;
                normals[i] = n;
                uvs[i] = new Vector2(u, 1f - v);
            }
        }

        var triangles = new int[rings * segments * 6];
        int t = 0;
        for (int r = 0; r < rings; r++)
        {
            for (int c = 0; c < segments; c++)
            {
                int a = r * columns + c;
                int b = a + columns;
                triangles[t++] = a; triangles[t++] = a + 1; triangles[t++] = b;
                triangles[t++] = a + 1; triangles[t++] = b + 1; triangles[t++] = b;
            }
        }

        var mesh = new Mesh { name = $"Sphere {segments}", vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
        mesh.RecalculateBounds();
        return mesh;
    }
}
