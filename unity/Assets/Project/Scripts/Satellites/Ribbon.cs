using UnityEngine;
using UnityEngine.Rendering;

namespace Satellites
{
    public class Ribbon
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly Vector3[] _vertices;
        private readonly Vector3[] _directions;
        private readonly Vector2[] _uvs;
        private readonly int[] _triangles;
        private readonly Mesh _mesh;
        private readonly MeshRenderer _renderer;

        public bool Visible
        {
            set => _renderer.enabled = value;
        }

        public Ribbon(string name, int points, Material material)
        {
            _vertices = new Vector3[points * 2];
            _directions = new Vector3[points * 2];
            _uvs = new Vector2[points * 2];
            _triangles = new int[(points - 1) * 6];
            for (int i = 0; i < points - 1; i++)
            {
                int at = i * 2;
                new[] { at, at + 1, at + 2, at + 1, at + 3, at + 2 }.CopyTo(_triangles, i * 6);
            }

            _mesh = new Mesh { name = name };
            _mesh.MarkDynamic();
            _renderer = CreateRenderer(name, _mesh, material);
        }

        public static MeshRenderer CreateRenderer(string name, Mesh mesh, Material material)
        {
            var line = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            line.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = line.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        public static void Paint(Renderer renderer, Color color)
        {
            var properties = new MaterialPropertyBlock();
            properties.SetColor(ColorId, color);
            renderer.SetPropertyBlock(properties);
        }

        public void Paint(Color color) => Paint(_renderer, color);

        public void Place(int index, Vector3 position, float faded)
        {
            _vertices[index * 2] = _vertices[index * 2 + 1] = position;
            _uvs[index * 2] = new Vector2(faded, -1f);
            _uvs[index * 2 + 1] = new Vector2(faded, 1f);
        }

        public void Apply(int count)
        {
            _mesh.Clear();
            if (count < 2) return;

            for (int i = 0; i < count; i++)
                _directions[i * 2] = _directions[i * 2 + 1] =
                    (_vertices[Mathf.Min(i + 1, count - 1) * 2] - _vertices[Mathf.Max(i - 1, 0) * 2]).normalized;

            _mesh.SetVertices(_vertices, 0, count * 2);
            _mesh.SetNormals(_directions, 0, count * 2);
            _mesh.SetUVs(0, _uvs, 0, count * 2);
            _mesh.SetTriangles(_triangles, 0, (count - 1) * 6, 0, false);
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e9f);
        }

        public void Destroy()
        {
            if (_renderer != null) Object.Destroy(_renderer.gameObject);
            Object.Destroy(_mesh);
        }
    }
}
