using Unity.Mathematics;
using UnityEngine;

namespace Geo
{
    public struct GlobePose
    {
        public double3 Position;
        public double3 Forward;
        public double3 Up;

        public static GlobePose LookingAt(double3 longitudeLatitudeHeight, float pitch, float distance)
        {
            var target = Wgs84.LongitudeLatitudeHeightToEcef(longitudeLatitudeHeight);
            var frame = Wgs84.EastUpNorthToEcef(target, longitudeLatitudeHeight, 1.0);
            double3 up = frame.c1.xyz;
            double3 north = frame.c2.xyz;

            math.sincos(math.radians((double)pitch), out var sin, out var cos);
            var forward = north * cos - up * sin;

            return new GlobePose
            {
                Position = target - forward * distance,
                Forward = forward,
                Up = north * sin + up * cos
            };
        }

        public static GlobePose LookingFrom(double3 longitudeLatitudeHeight, double azimuth, double elevation)
        {
            var position = Wgs84.LongitudeLatitudeHeightToEcef(longitudeLatitudeHeight);
            var frame = Wgs84.EastUpNorthToEcef(position, longitudeLatitudeHeight, 1.0);
            math.sincos(math.radians(azimuth), out var sin, out var cos);
            var ahead = frame.c0.xyz * sin + frame.c2.xyz * cos;
            double3 up = frame.c1.xyz;
            math.sincos(math.radians(elevation), out var rise, out var level);

            return new GlobePose { Position = position, Forward = ahead * level + up * rise, Up = up * level - ahead * rise };
        }

        public static GlobePose Of(Transform transform, Georeference georeference)
        {
            var p = transform.position;
            return new GlobePose
            {
                Position = georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(p.x, p.y, p.z)),
                Forward = ToEcef(georeference, transform.forward),
                Up = ToEcef(georeference, transform.up)
            };
        }

        public Quaternion Rotation(Georeference georeference) =>
            Quaternion.LookRotation(ToUnity(georeference, Forward), ToUnity(georeference, Up));

        public static Vector3 ToUnity(Georeference georeference, double3 direction)
        {
            var d = math.normalize(georeference.TransformEarthCenteredEarthFixedDirectionToUnity(direction));
            return new Vector3((float)d.x, (float)d.y, (float)d.z);
        }

        private static double3 ToEcef(Georeference georeference, Vector3 direction) =>
            math.normalize(math.mul(georeference.localToEcefMatrix, new double4(direction.x, direction.y, direction.z, 0.0)).xyz);
    }

    public class GlobeFlight
    {
        private const double HorizontalShare = 0.75;

        private readonly GlobePose _from;
        private readonly GlobePose _to;
        private readonly double3 _fromDirection;
        private readonly double3 _toDirection;
        private readonly double _angle;
        private readonly double _fromHeight;
        private readonly double _toHeight;
        private readonly double _climb;

        public GlobeFlight(GlobePose from, GlobePose to)
        {
            _from = from;
            _to = to;
            _fromDirection = math.normalize(from.Position);
            _toDirection = math.normalize(to.Position);
            _angle = math.acos(math.clamp(math.dot(_fromDirection, _toDirection), -1.0, 1.0));
            _fromHeight = math.max(math.length(from.Position) - EllipsoidRadius(_fromDirection), 1.0);
            _toHeight = math.max(math.length(to.Position) - EllipsoidRadius(_toDirection), 1.0);

            double cruise = math.min(_angle * Wgs84.SemiMajorAxis * 0.5, 6000000.0);
            _climb = math.max(0.0, math.log(math.max(cruise, 1.0)) - 0.5 * (math.log(_fromHeight) + math.log(_toHeight)));
        }

        public double Angle => _angle;

        public GlobePose Target => _to;

        public void Apply(Transform transform, GlobeAnchor anchor, Georeference georeference, double progress)
        {
            if (progress >= 1.0)
            {
                anchor.positionEarthCenteredEarthFixed = _to.Position;
                transform.rotation = _to.Rotation(georeference);
                return;
            }

            double start = 0.5 * (1.0 - HorizontalShare) * (_climb > 0.0 ? 1.0 : 0.0);
            var direction = Direction(math.smoothstep(start, start + HorizontalShare, progress));

            double vertical = math.smoothstep(0.0, 1.0, progress);
            double height = math.exp(math.lerp(math.log(_fromHeight), math.log(_toHeight), vertical)
                                     + _climb * 4.0 * vertical * (1.0 - vertical));

            anchor.positionEarthCenteredEarthFixed = direction * (EllipsoidRadius(direction) + height);

            var here = GlobePose.ToUnity(georeference, direction);
            var from = Quaternion.FromToRotation(GlobePose.ToUnity(georeference, _fromDirection), here) * _from.Rotation(georeference);
            var to = Quaternion.FromToRotation(GlobePose.ToUnity(georeference, _toDirection), here) * _to.Rotation(georeference);
            transform.rotation = Quaternion.Slerp(from, to, (float)math.smoothstep(0.1, 1.0, progress));
        }

        private double3 Direction(double t)
        {
            if (_angle < 1e-9) return _toDirection;

            var axis = _toDirection - _fromDirection * math.dot(_toDirection, _fromDirection);
            if (math.lengthsq(axis) < 1e-18)
                axis = math.cross(_fromDirection, math.abs(_fromDirection.z) < 0.9 ? new double3(0, 0, 1) : new double3(1, 0, 0));

            math.sincos(_angle * t, out var sin, out var cos);
            return math.normalize(_fromDirection * cos + math.normalize(axis) * sin);
        }

        private static double EllipsoidRadius(double3 direction) =>
            1.0 / math.sqrt((direction.x * direction.x + direction.y * direction.y) / (Wgs84.SemiMajorAxis * Wgs84.SemiMajorAxis)
                            + direction.z * direction.z / (Wgs84.SemiMinorAxis * Wgs84.SemiMinorAxis));
    }
}
