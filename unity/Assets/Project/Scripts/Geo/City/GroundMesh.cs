using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Geo.City
{
    public class GroundMesh
    {
        private const float SimplifyDistance = 1f / 2500f;

        private struct Road
        {
            public int Order;
            public float Width;
            public Color32 Color;
            public float Light;
        }

        private static readonly Dictionary<string, Road> Roads = new()
        {
            { "motorway", new Road { Order = 6, Width = 24f, Color = new Color32(158, 148, 134, 235), Light = 1f } },
            { "trunk", new Road { Order = 5, Width = 19f, Color = new Color32(152, 146, 136, 235), Light = 1f } },
            { "primary", new Road { Order = 4, Width = 15f, Color = new Color32(146, 144, 140, 230), Light = 0.95f } },
            { "secondary", new Road { Order = 3, Width = 12f, Color = new Color32(140, 140, 138, 225), Light = 0.85f } },
            { "tertiary", new Road { Order = 2, Width = 10f, Color = new Color32(134, 134, 134, 220), Light = 0.75f } },
            { "minor", new Road { Order = 1, Width = 7f, Color = new Color32(128, 128, 128, 210), Light = 0.55f } },
            { "busway", new Road { Order = 1, Width = 7f, Color = new Color32(128, 128, 128, 210), Light = 0.5f } },
            { "service", new Road { Order = 0, Width = 4.5f, Color = new Color32(126, 124, 122, 170), Light = 0.25f } },
            { "track", new Road { Order = 0, Width = 3f, Color = new Color32(150, 134, 108, 130), Light = 0f } },
            { "path", new Road { Order = 0, Width = 2.5f, Color = new Color32(172, 162, 142, 120), Light = 0f } },
            { "rail", new Road { Order = 1, Width = 5f, Color = new Color32(92, 84, 78, 200), Light = 0f } },
            { "transit", new Road { Order = 1, Width = 3.5f, Color = new Color32(96, 90, 86, 170), Light = 0f } }
        };

        private static readonly Dictionary<string, Color32> Areas = new()
        {
            { "wood", new Color32(44, 66, 36, 110) },
            { "grass", new Color32(96, 116, 66, 95) },
            { "farmland", new Color32(140, 138, 88, 40) },
            { "sand", new Color32(206, 190, 150, 150) },
            { "ice", new Color32(236, 242, 248, 200) },
            { "wetland", new Color32(82, 104, 76, 110) },
            { "residential", new Color32(150, 144, 134, 70) },
            { "suburb", new Color32(150, 144, 134, 50) },
            { "commercial", new Color32(158, 152, 146, 90) },
            { "retail", new Color32(160, 152, 146, 90) },
            { "industrial", new Color32(146, 144, 146, 100) },
            { "railway", new Color32(116, 108, 100, 120) },
            { "cemetery", new Color32(92, 114, 72, 130) },
            { "pitch", new Color32(88, 122, 72, 140) },
            { "stadium", new Color32(120, 132, 108, 120) },
            { "playground", new Color32(168, 152, 112, 120) },
            { "park", new Color32(90, 114, 64, 70) }
        };

        private static readonly Color32 Water = new(38, 66, 88, 225);

        private readonly List<Vector3> _vertices = new();
        private readonly List<Color32> _colors = new();
        private readonly List<Vector2> _light = new();
        private readonly List<int> _indices = new();
        private readonly List<int> _lightIndices = new();
        private readonly List<List<float2>> _parts = new();
        private readonly List<float2> _points = new();
        private readonly List<int> _triangles = new();
        private readonly float _tileWidth;

        public GroundMesh(float tileWidth)
        {
            _tileWidth = tileWidth;
        }

        public IEnumerable<int> Add(VectorTile tile)
        {
            foreach (string layer in new[] { "landuse", "landcover", "park" })
            {
                foreach (var feature in tile.Features(layer))
                {
                    if (feature.Shape != VectorTile.Shape.Polygon) continue;
                    string kind = layer == "park" ? "park" : feature.Text("class");
                    if (kind == null || !Areas.TryGetValue(kind, out var color)) continue;
                    AddArea(feature, color);
                    yield return 0;
                }
            }

            foreach (var feature in tile.Features("water"))
            {
                if (feature.Shape == VectorTile.Shape.Polygon) AddArea(feature, Water);
                yield return 0;
            }

            foreach (var feature in tile.Features("waterway"))
            {
                if (feature.Shape != VectorTile.Shape.Line || feature.Text("brunnel") == "tunnel") continue;
                AddLines(feature, feature.Text("class") == "river" ? 14f : 4f, Water, 0f);
                yield return 0;
            }

            for (int order = 0; order <= 6; order++)
            {
                foreach (var feature in tile.Features("transportation"))
                {
                    if (feature.Shape != VectorTile.Shape.Line || feature.Text("brunnel") == "tunnel") continue;
                    string kind = feature.Text("class");
                    if (kind == null || !Roads.TryGetValue(kind, out var road) || road.Order != order) continue;
                    AddLines(feature, road.Width, road.Color, road.Light);
                    yield return 0;
                }
            }
        }

        private void AddArea(VectorTile.Feature feature, Color32 color)
        {
            feature.ReadParts(_parts);
            foreach (var ring in _parts) Simplify(ring);

            foreach (var polygon in Polygon.Group(_parts))
            {
                _points.Clear();
                _triangles.Clear();
                Polygon.Triangulate(polygon, _points, _triangles);

                int start = _vertices.Count;
                foreach (var point in _points) AddVertex(point, color, 0f, 0f);
                foreach (int index in _triangles) _indices.Add(start + index);
            }
        }

        private void AddLines(VectorTile.Feature feature, float metres, Color32 color, float light)
        {
            feature.ReadParts(_parts);
            float half = metres / _tileWidth * 0.5f;

            foreach (var line in _parts)
            {
                Simplify(line);
                if (line.Count < 2) continue;

                AddRibbon(line, half, color, 0f, _indices);
                if (light > 0f) AddRibbon(line, half * 2.6f, default, light, _lightIndices);
            }
        }

        private void AddRibbon(List<float2> line, float half, Color32 color, float light, List<int> indices)
        {
            int start = _vertices.Count;
            for (int i = 0; i < line.Count; i++)
            {
                var before = math.normalizesafe(line[i] - line[math.max(i - 1, 0)]);
                var after = math.normalizesafe(line[math.min(i + 1, line.Count - 1)] - line[i]);
                var tangent = math.normalizesafe(before + after, math.any(after != 0f) ? after : before);
                var normal = new float2(-tangent.y, tangent.x);
                var reference = math.any(after != 0f) ? after : before;
                float miter = 1f / math.max(math.abs(math.dot(tangent, reference)), 0.5f);

                AddVertex(line[i] + normal * half * miter, color, light, -1f);
                AddVertex(line[i] - normal * half * miter, color, light, 1f);

                if (i == 0) continue;
                int v = start + i * 2;
                indices.Add(v - 2); indices.Add(v - 1); indices.Add(v);
                indices.Add(v); indices.Add(v - 1); indices.Add(v + 1);
            }
        }

        private void AddVertex(float2 point, Color32 color, float light, float side)
        {
            _vertices.Add(new Vector3(point.x, point.y, 0f));
            _colors.Add(color);
            _light.Add(new Vector2(light, side));
        }

        private static void Simplify(List<float2> line)
        {
            for (int i = line.Count - 2; i > 0 && line.Count > 4; i--)
                if (math.distancesq(line[i], line[i + 1]) < SimplifyDistance * SimplifyDistance) line.RemoveAt(i);
        }

        public Mesh ToMesh()
        {
            var mesh = new Mesh { name = "City ground", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(_vertices);
            mesh.SetColors(_colors);
            mesh.SetUVs(0, _light);
            mesh.subMeshCount = 2;
            mesh.SetIndices(_indices, MeshTopology.Triangles, 0, false);
            mesh.SetIndices(_lightIndices, MeshTopology.Triangles, 1, false);
            return mesh;
        }
    }
}
