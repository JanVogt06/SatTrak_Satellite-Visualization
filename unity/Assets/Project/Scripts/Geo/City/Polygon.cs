using System.Collections.Generic;
using Unity.Mathematics;

namespace Geo.City
{
    public static class Polygon
    {
        private class Node
        {
            public int Index;
            public float2 Point;
            public Node Previous;
            public Node Next;
        }

        private struct Bounds
        {
            public float2 Min;
            public float2 Max;
        }

        public static float SignedArea(List<float2> ring)
        {
            float sum = 0f;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                sum += (ring[j].x - ring[i].x) * (ring[i].y + ring[j].y);
            return 0.5f * sum;
        }

        public static List<List<List<float2>>> Group(List<List<float2>> rings)
        {
            var polygons = new List<List<List<float2>>>();
            foreach (var ring in rings)
            {
                RemoveDuplicates(ring);
                if (ring.Count < 3) continue;

                if (SignedArea(ring) > 0f) polygons.Add(new List<List<float2>> { ring });
                else if (polygons.Count > 0) polygons[^1].Add(ring);
            }

            return polygons;
        }

        public static void Triangulate(List<List<float2>> polygon, List<float2> points, List<int> triangles)
        {
            int first = points.Count;
            var outer = Link(polygon[0], points);

            if (polygon.Count > 1)
            {
                var holes = new List<Node>();
                for (int i = 1; i < polygon.Count; i++)
                    holes.Add(Leftmost(Link(polygon[i], points)));
                holes.Sort((a, b) => a.Point.x.CompareTo(b.Point.x));
                foreach (var hole in holes)
                    outer = Bridge(hole, outer);
            }

            Clip(outer, triangles, (points.Count - first) * 2 + polygon.Count * 4);
        }

        private static void RemoveDuplicates(List<float2> ring)
        {
            for (int i = ring.Count - 1; i >= 0 && ring.Count > 1; i--)
                if (ring[i].Equals(ring[(i + 1) % ring.Count])) ring.RemoveAt(i);
        }

        private static Node Link(List<float2> ring, List<float2> points)
        {
            Node start = null, last = null;
            foreach (var point in ring)
            {
                var node = new Node { Index = points.Count, Point = point };
                points.Add(point);
                if (start == null) start = node;
                else
                {
                    last.Next = node;
                    node.Previous = last;
                }
                last = node;
            }

            last.Next = start;
            start.Previous = last;
            return start;
        }

        private static Node Leftmost(Node start)
        {
            var best = start;
            for (var p = start.Next; p != start; p = p.Next)
                if (p.Point.x < best.Point.x) best = p;
            return best;
        }

        private static Node Bridge(Node hole, Node outer)
        {
            var h = hole.Point;
            float bestX = float.NegativeInfinity;
            Node candidate = null;

            var p = outer;
            do
            {
                var a = p.Point;
                var b = p.Next.Point;
                if ((a.y <= h.y && b.y >= h.y || b.y <= h.y && a.y >= h.y) && a.y != b.y)
                {
                    float x = a.x + (h.y - a.y) * (b.x - a.x) / (b.y - a.y);
                    if (x <= h.x && x > bestX)
                    {
                        bestX = x;
                        candidate = a.x < b.x ? p : p.Next;
                    }
                }
                p = p.Next;
            } while (p != outer);

            if (candidate == null) return outer;

            var hit = new float2(bestX, h.y);
            var corner = candidate.Point;
            var chosen = candidate;
            float bestSlope = float.PositiveInfinity;

            p = candidate;
            do
            {
                if (p.Point.x <= h.x && p.Point.x >= corner.x && !p.Point.Equals(h)
                    && (Inside(h, hit, corner, p.Point) || Inside(h, corner, hit, p.Point)))
                {
                    float slope = math.abs(h.y - p.Point.y) / math.max(h.x - p.Point.x, 1e-9f);
                    if (slope < bestSlope && IsVisibleFrom(p, h))
                    {
                        bestSlope = slope;
                        chosen = p;
                    }
                }
                p = p.Next;
            } while (p != candidate);

            var outerCopy = new Node { Index = chosen.Index, Point = chosen.Point };
            var holeCopy = new Node { Index = hole.Index, Point = hole.Point };
            var after = chosen.Next;
            var before = hole.Previous;

            chosen.Next = hole;
            hole.Previous = chosen;
            before.Next = holeCopy;
            holeCopy.Previous = before;
            holeCopy.Next = outerCopy;
            outerCopy.Previous = holeCopy;
            outerCopy.Next = after;
            after.Previous = outerCopy;
            return outer;
        }

        private static bool IsVisibleFrom(Node node, float2 point) =>
            Cross(node.Previous.Point, node.Point, node.Next.Point) >= 0f
                ? Cross(node.Previous.Point, node.Point, point) >= 0f && Cross(node.Point, node.Next.Point, point) >= 0f
                : Cross(node.Previous.Point, node.Point, point) >= 0f || Cross(node.Point, node.Next.Point, point) >= 0f;

        private static void Clip(Node ear, List<int> triangles, int limit)
        {
            var stop = ear;
            bool forced = false;
            limit *= 4;

            while (ear.Previous != ear.Next && limit-- > 0)
            {
                var previous = ear.Previous;
                var next = ear.Next;
                float area = Cross(previous.Point, ear.Point, next.Point);

                if (area == 0f || forced && area > 0f || area > 0f && IsEar(ear))
                {
                    if (area > 0f)
                    {
                        triangles.Add(previous.Index);
                        triangles.Add(ear.Index);
                        triangles.Add(next.Index);
                    }

                    previous.Next = next;
                    next.Previous = previous;
                    ear = next.Next;
                    stop = ear;
                    forced = false;
                    continue;
                }

                ear = next;
                if (ear != stop) continue;
                if (forced) return;
                forced = true;
            }
        }

        private static bool IsEar(Node ear)
        {
            var a = ear.Previous.Point;
            var b = ear.Point;
            var c = ear.Next.Point;
            var bounds = new Bounds { Min = math.min(a, math.min(b, c)), Max = math.max(a, math.max(b, c)) };

            for (var p = ear.Next.Next; p != ear.Previous; p = p.Next)
            {
                var q = p.Point;
                if (q.x < bounds.Min.x || q.x > bounds.Max.x || q.y < bounds.Min.y || q.y > bounds.Max.y) continue;
                if (q.Equals(a) || q.Equals(b) || q.Equals(c)) continue;
                if (Inside(a, b, c, q) && Cross(p.Previous.Point, q, p.Next.Point) <= 0f) return false;
            }

            return true;
        }

        private static float Cross(float2 a, float2 b, float2 c) =>
            (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);

        private static bool Inside(float2 a, float2 b, float2 c, float2 p) =>
            Cross(a, b, p) >= 0f && Cross(b, c, p) >= 0f && Cross(c, a, p) >= 0f;
    }
}
