using System;
using System.Collections.Generic;
using System.Text;
using Unity.Mathematics;

namespace Geo.City
{
    public class VectorTile
    {
        public enum Shape
        {
            Unknown = 0,
            Point = 1,
            Line = 2,
            Polygon = 3
        }

        public class Feature
        {
            private readonly Layer _layer;
            private readonly byte[] _data;
            private readonly int2 _tags;
            private readonly int2 _geometry;

            public readonly Shape Shape;

            internal Feature(Layer layer, byte[] data, Shape shape, int2 tags, int2 geometry)
            {
                _layer = layer;
                _data = data;
                Shape = shape;
                _tags = tags;
                _geometry = geometry;
            }

            public string Text(string key) => Value(key) as string;

            public float Number(string key, float fallback) => Value(key) is double number ? (float)number : fallback;

            public bool Flag(string key) => Value(key) is bool flag && flag;

            private object Value(string key)
            {
                int wanted = _layer.Keys.IndexOf(key);
                if (wanted < 0) return null;

                var reader = new Reader(_data, _tags);
                while (!reader.AtEnd)
                {
                    int k = (int)reader.Varint();
                    int v = (int)reader.Varint();
                    if (k == wanted) return _layer.Values[v];
                }

                return null;
            }

            public void ReadParts(List<List<float2>> parts)
            {
                parts.Clear();
                var reader = new Reader(_data, _geometry);
                float scale = 1f / _layer.Extent;
                int x = 0, y = 0;
                List<float2> current = null;

                while (!reader.AtEnd)
                {
                    uint command = (uint)reader.Varint();
                    int count = (int)(command >> 3);
                    switch (command & 7)
                    {
                        case 1:
                        case 2:
                            for (int i = 0; i < count; i++)
                            {
                                x += reader.ZigZag();
                                y += reader.ZigZag();
                                if ((command & 7) == 1)
                                {
                                    current = new List<float2>();
                                    parts.Add(current);
                                }
                                current?.Add(new float2(x * scale, y * scale));
                            }
                            break;
                    }
                }
            }
        }

        public class Layer
        {
            public string Name;
            public int Extent = 4096;
            public readonly List<string> Keys = new();
            public readonly List<object> Values = new();
            public readonly List<Feature> Features = new();
        }

        private readonly Dictionary<string, Layer> _layers = new();

        public IReadOnlyList<Feature> Features(string layer) =>
            _layers.TryGetValue(layer, out var found) ? found.Features : Array.Empty<Feature>();

        public static VectorTile Parse(byte[] data)
        {
            var tile = new VectorTile();
            var reader = new Reader(data, new int2(0, data.Length));
            while (reader.Next(out int field))
            {
                if (field == 3)
                {
                    var layer = ParseLayer(data, reader.Block());
                    if (layer.Name != null) tile._layers[layer.Name] = layer;
                }
                else reader.Skip();
            }

            return tile;
        }

        private static Layer ParseLayer(byte[] data, int2 range)
        {
            var layer = new Layer();
            var reader = new Reader(data, range);
            while (reader.Next(out int field))
            {
                switch (field)
                {
                    case 1: layer.Name = reader.Text(); break;
                    case 2: layer.Features.Add(ParseFeature(layer, data, reader.Block())); break;
                    case 3: layer.Keys.Add(reader.Text()); break;
                    case 4: layer.Values.Add(ParseValue(data, reader.Block())); break;
                    case 5: layer.Extent = (int)reader.Varint(); break;
                    default: reader.Skip(); break;
                }
            }

            return layer;
        }

        private static Feature ParseFeature(Layer layer, byte[] data, int2 range)
        {
            var shape = Shape.Unknown;
            int2 tags = default, geometry = default;
            var reader = new Reader(data, range);
            while (reader.Next(out int field))
            {
                switch (field)
                {
                    case 2: tags = reader.Block(); break;
                    case 3: shape = (Shape)reader.Varint(); break;
                    case 4: geometry = reader.Block(); break;
                    default: reader.Skip(); break;
                }
            }

            return new Feature(layer, data, shape, tags, geometry);
        }

        private static object ParseValue(byte[] data, int2 range)
        {
            var reader = new Reader(data, range);
            object value = null;
            while (reader.Next(out int field))
            {
                switch (field)
                {
                    case 1: value = reader.Text(); break;
                    case 2: value = (double)reader.Float(); break;
                    case 3: value = reader.Double(); break;
                    case 4:
                    case 5: value = (double)(long)reader.Varint(); break;
                    case 6:
                        ulong raw = reader.Varint();
                        value = (double)((long)(raw >> 1) ^ -(long)(raw & 1));
                        break;
                    case 7: value = reader.Varint() != 0; break;
                    default: reader.Skip(); break;
                }
            }

            return value;
        }

        private struct Reader
        {
            private readonly byte[] _data;
            private readonly int _end;
            private int _at;
            private int _wire;

            public Reader(byte[] data, int2 range)
            {
                _data = data;
                _at = range.x;
                _end = range.y;
                _wire = 0;
            }

            public bool AtEnd => _at >= _end;

            public bool Next(out int field)
            {
                field = 0;
                if (AtEnd) return false;
                ulong key = Varint();
                field = (int)(key >> 3);
                _wire = (int)(key & 7);
                return true;
            }

            public ulong Varint()
            {
                ulong result = 0;
                for (int shift = 0; shift < 64; shift += 7)
                {
                    byte b = _data[_at++];
                    result |= (ulong)(b & 0x7F) << shift;
                    if (b < 0x80) break;
                }

                return result;
            }

            public int ZigZag()
            {
                uint raw = (uint)Varint();
                return (int)(raw >> 1) ^ -(int)(raw & 1);
            }

            public int2 Block()
            {
                int length = (int)Varint();
                var range = new int2(_at, _at + length);
                _at += length;
                return range;
            }

            public string Text()
            {
                var range = Block();
                return Encoding.UTF8.GetString(_data, range.x, range.y - range.x);
            }

            public float Float()
            {
                float value = BitConverter.ToSingle(_data, _at);
                _at += 4;
                return value;
            }

            public double Double()
            {
                double value = BitConverter.ToDouble(_data, _at);
                _at += 8;
                return value;
            }

            public void Skip()
            {
                switch (_wire)
                {
                    case 0: Varint(); break;
                    case 1: _at += 8; break;
                    case 2: Block(); break;
                    case 5: _at += 4; break;
                    default: throw new InvalidOperationException($"vector tile has an unknown wire type {_wire}");
                }
            }
        }
    }
}
