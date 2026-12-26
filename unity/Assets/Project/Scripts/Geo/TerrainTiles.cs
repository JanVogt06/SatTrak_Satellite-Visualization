using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Networking;

namespace Geo
{
    public class TerrainTiles : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Georeference _georeference;
        [SerializeField] private Camera _camera;
        [SerializeField] private Shader _shader;

        [Tooltip("Globe below the terrain, drawn like the terrain while tiles are shown")]
        [SerializeField] private MeshRenderer _globe;

        [Tooltip("Metres the globe sinks below the terrain")]
        [SerializeField] private float _globeSink = 15000f;

        [Header("Sources")]
        [Tooltip("Terrarium encoded elevation tiles, {z}/{x}/{y} in Web Mercator")]
        [SerializeField] private string _elevationUrl = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{z}/{x}/{y}.png";

        [Tooltip("Imagery tiles on the same grid as the elevation")]
        [SerializeField] private string _imageryUrl = "https://tiles.maps.eox.at/wmts/1.0.0/s2cloudless_3857/default/g/{z}/{y}/{x}.jpg";

        [Header("Detail")]
        [Tooltip("Camera altitude in metres above which no terrain is shown")]
        [SerializeField] private float _maxAltitude = 1500000f;

        [SerializeField] private int _rootZoom = 5;
        [SerializeField] private int _rootRadius = 3;
        [SerializeField] private int _maxZoom = 14;

        [Tooltip("A tile is split while the camera is closer than this many tile widths")]
        [SerializeField] private float _splitDistance = 3.5f;

        [SerializeField] private int _gridSegments = 32;

        [Tooltip("Skirt depth as a fraction of the tile width, hides cracks between detail levels")]
        [SerializeField] private float _skirtFraction = 0.02f;

        [Tooltip("Levels between a tile and the coarser tiles loaded before it to cover its area")]
        [SerializeField] private int _coverStep = 2;

        [Tooltip("How far a coarse stand-in sinks below the finer tiles, as a fraction of its width")]
        [SerializeField] private float _standInSinkFraction = 0.01f;

        [Header("Loading")]
        [SerializeField] private int _maxConcurrentTiles = 16;
        [SerializeField] private int _cacheSize = 400;
        [SerializeField] private float _selectionInterval = 0.2f;

        [Tooltip("Seconds until a tile that failed to load is asked for again")]
        [SerializeField] private float _retryDelay = 10f;

        private const double EarthCircumference = 40075016.686;
        private const double HorizonMargin = 1500.0;

        private readonly Dictionary<TerrainTileKey, TerrainTile> _tiles = new();
        private readonly HashSet<TerrainTileKey> _shown = new();
        private readonly HashSet<TerrainTileKey> _standIns = new();
        private readonly List<TerrainTileKey> _leaves = new();
        private readonly List<TerrainTileKey> _aheadLeaves = new();
        private readonly Dictionary<TerrainTileKey, double> _wanted = new();
        private Material _material;
        private Material _globeMaterial;
        private Material _globeSpaceMaterial;
        private int _loading;
        private float _nextSelection;

        public double3? Ahead { get; set; }

        private void Awake()
        {
            _material = new Material(_shader) { name = "Terrain" };
            _globeSpaceMaterial = _globe.sharedMaterial;
            _globeMaterial = new Material(_shader) { name = "Globe below terrain", mainTexture = _globeSpaceMaterial.mainTexture };
            _globeMaterial.SetFloat("_Sink", _globeSink);
        }

        private void Update()
        {
            if (_georeference == null || _camera == null) return;

            foreach (var key in _shown)
                _tiles[key].RebuildIfMoved(_georeference, SkirtDepth(key));

            if (Time.unscaledTime < _nextSelection) return;
            _nextSelection = Time.unscaledTime + _selectionInterval;

            var p = _camera.transform.position;
            var cameraEcef = _georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(p.x, p.y, p.z));
            var cameraLlh = Wgs84.EcefToLongitudeLatitudeHeight(cameraEcef);

            PrepareAhead();
            Request();

            bool aboveTerrain = cameraLlh.z > _maxAltitude;
            _globe.sharedMaterial = aboveTerrain ? _globeSpaceMaterial : _globeMaterial;

            if (aboveTerrain)
            {
                Show(new HashSet<TerrainTileKey>());
                return;
            }

            SelectAround(cameraEcef, cameraLlh, _leaves);

            _wanted.Clear();
            var f = _camera.transform.forward;
            var forward = math.normalize(math.mul(_georeference.localToEcefMatrix, new double4(f.x, f.y, f.z, 0.0)).xyz);
            Want(_leaves, cameraEcef, forward, 1.0);

            Request();
            Show(Displayed());
            Evict();
        }

        private void PrepareAhead()
        {
            _wanted.Clear();
            if (!Ahead.HasValue) return;

            SelectAround(Ahead.Value, Wgs84.EcefToLongitudeLatitudeHeight(Ahead.Value), _aheadLeaves);
            Want(_aheadLeaves, Ahead.Value, default, 0.5);
            Touch(_aheadLeaves);
        }

        private void SelectAround(double3 cameraEcef, double3 cameraLlh, List<TerrainTileKey> leaves)
        {
            leaves.Clear();
            var root = TerrainTileKey.Containing(_rootZoom, cameraLlh.x, cameraLlh.y);
            int rows = 1 << _rootZoom;
            for (int dy = -_rootRadius; dy <= _rootRadius; dy++)
            {
                int y = root.Y + dy;
                if (y < 0 || y >= rows) continue;
                for (int dx = -_rootRadius; dx <= _rootRadius; dx++)
                    Select(new TerrainTileKey(_rootZoom, root.X + dx, y), cameraEcef, math.max(cameraLlh.z, 0.0), leaves);
            }
        }

        private void Select(TerrainTileKey key, double3 cameraEcef, double altitude, List<TerrainTileKey> leaves)
        {
            var center = TileCenterEcef(key, GroundHeight(key));
            double width = TileWidth(key);

            double horizon = math.acos(Wgs84.SemiMajorAxis / (Wgs84.SemiMajorAxis + altitude + HorizonMargin));
            double angle = math.acos(math.clamp(math.dot(math.normalize(center), math.normalize(cameraEcef)), -1.0, 1.0));
            if (angle > horizon + width / Wgs84.SemiMajorAxis) return;

            double distance = math.distance(center, cameraEcef);
            if (key.Zoom < _maxZoom && distance < _splitDistance * width)
            {
                for (int i = 0; i < 4; i++)
                    Select(key.Child(i), cameraEcef, altitude, leaves);
                return;
            }

            leaves.Add(key);
        }

        private void Want(List<TerrainTileKey> leaves, double3 cameraEcef, double3 forward, double weight)
        {
            foreach (var leaf in leaves)
            {
                for (var key = leaf; ; key = Ancestor(key, math.max(_rootZoom, key.Zoom - _coverStep)))
                {
                    if (_tiles.TryGetValue(key, out var tile))
                    {
                        if (tile.Status == TerrainTile.State.Ready) break;
                    }
                    else if (!_wanted.ContainsKey(key))
                        _wanted[key] = Urgency(key, cameraEcef, forward) * weight;

                    if (key.Zoom == _rootZoom) break;
                }
            }
        }

        private double Urgency(TerrainTileKey key, double3 cameraEcef, double3 forward)
        {
            double width = TileWidth(key);
            var offset = TileCenterEcef(key, GroundHeight(key)) - cameraEcef;
            double distance = math.length(offset);
            bool behind = math.dot(offset, forward) < -width;
            return math.max(distance - width * 0.7, 0.0) / width + (behind ? 4.0 : 0.0);
        }

        private void Request()
        {
            if (_loading >= _maxConcurrentTiles) return;

            foreach (var key in _wanted.OrderBy(w => w.Value).Take(_maxConcurrentTiles - _loading).Select(w => w.Key).ToList())
            {
                var tile = new TerrainTile(key, _gridSegments);
                _tiles[key] = tile;
                StartCoroutine(Load(tile));
            }
        }

        private IEnumerator Load(TerrainTile tile)
        {
            _loading++;

            using var elevation = UnityWebRequestTexture.GetTexture(tile.Key.Format(_elevationUrl), false);
            using var imagery = UnityWebRequestTexture.GetTexture(tile.Key.Format(_imageryUrl), true);
            var elevationOp = elevation.SendWebRequest();
            var imageryOp = imagery.SendWebRequest();
            yield return elevationOp;
            yield return imageryOp;

            _loading--;

            if (imagery.result != UnityWebRequest.Result.Success)
            {
                tile.Status = TerrainTile.State.Failed;
                yield return new WaitForSecondsRealtime(_retryDelay);
                _tiles.Remove(tile.Key);
                yield break;
            }

            Texture2D terrarium = null;
            if (elevation.result == UnityWebRequest.Result.Success)
                terrarium = DownloadHandlerTexture.GetContent(elevation);

            tile.SetElevation(terrarium);
            if (terrarium != null) Destroy(terrarium);

            tile.SetImagery(DownloadHandlerTexture.GetContent(imagery));
            tile.Build(transform, _material, _georeference, SkirtDepth(tile.Key));
            tile.Visible = _shown.Contains(tile.Key);
            tile.Status = TerrainTile.State.Ready;
        }

        private HashSet<TerrainTileKey> Displayed()
        {
            _standIns.Clear();
            var shown = new HashSet<TerrainTileKey>();

            foreach (var leaf in _leaves)
            {
                if (IsReady(leaf))
                {
                    shown.Add(leaf);
                    continue;
                }

                for (var k = leaf; k.Zoom > _rootZoom;)
                {
                    k = k.Parent;
                    if (IsReady(k))
                    {
                        _standIns.Add(k);
                        break;
                    }
                }
            }

            shown.UnionWith(_standIns);
            return shown;
        }

        private static TerrainTileKey Ancestor(TerrainTileKey key, int zoom)
        {
            while (key.Zoom > zoom) key = key.Parent;
            return key;
        }

        private bool IsReady(TerrainTileKey key) =>
            _tiles.TryGetValue(key, out var tile) && tile.Status == TerrainTile.State.Ready;

        private void Show(HashSet<TerrainTileKey> shown)
        {
            foreach (var key in _shown)
                if (!shown.Contains(key) && _tiles.TryGetValue(key, out var tile))
                    tile.Visible = false;

            _shown.Clear();
            foreach (var key in shown)
            {
                var tile = _tiles[key];
                tile.RebuildIfMoved(_georeference, SkirtDepth(key));
                tile.Sink = _standIns.Contains(key) ? (float)(TileWidth(key) * _standInSinkFraction) : 0f;
                tile.Visible = true;
                tile.LastUsed = Time.unscaledTime;
                _shown.Add(key);
            }

            Touch(_leaves);
        }

        private void Touch(List<TerrainTileKey> leaves)
        {
            foreach (var leaf in leaves)
                for (var key = leaf; ; key = Ancestor(key, math.max(_rootZoom, key.Zoom - _coverStep)))
                {
                    if (_tiles.TryGetValue(key, out var tile)) tile.LastUsed = Time.unscaledTime;
                    if (key.Zoom == _rootZoom) break;
                }
        }

        private void Evict()
        {
            if (_tiles.Count <= _cacheSize) return;

            var stale = _tiles.Values
                .Where(t => t.Status == TerrainTile.State.Ready && !_shown.Contains(t.Key))
                .OrderBy(t => t.LastUsed)
                .Take(_tiles.Count - _cacheSize)
                .ToList();

            foreach (var tile in stale)
            {
                tile.Destroy();
                _tiles.Remove(tile.Key);
            }
        }

        private float SkirtDepth(TerrainTileKey key) => (float)(TileWidth(key) * _skirtFraction);

        public static double3 TileCenterEcef(TerrainTileKey key, double height) =>
            Wgs84.LongitudeLatitudeHeightToEcef(new double3(key.LongitudeLatitude(0.5, 0.5), height));

        public static double TileWidth(TerrainTileKey key)
        {
            double lat = key.LongitudeLatitude(0.5, 0.5).y;
            return EarthCircumference * math.cos(math.radians(lat)) / (1 << key.Zoom);
        }

        public bool TryGetReady(TerrainTileKey key, out TerrainTile tile) =>
            _tiles.TryGetValue(key, out tile) && tile.Status == TerrainTile.State.Ready;

        public float GroundHeight(TerrainTileKey key)
        {
            var middle = key.LongitudeLatitude(0.5, 0.5);
            return GroundHeight(middle.x, middle.y);
        }

        public float GroundHeight(double longitude, double latitude)
        {
            var key = TerrainTileKey.Containing(_maxZoom, longitude, latitude, out var within);
            while (true)
            {
                if (TryGetReady(key, out var tile)) return tile.SampleHeight(within.x, within.y);
                if (key.Zoom <= _rootZoom) return 0f;
                within = (within + new double2(key.X & 1, key.Y & 1)) * 0.5;
                key = key.Parent;
            }
        }

        public float HeightAboveGround(Vector3 position)
        {
            var llh = Wgs84.EcefToLongitudeLatitudeHeight(
                _georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(position.x, position.y, position.z)));
            return (float)llh.z - GroundHeight(llh.x, llh.y);
        }

        private void OnDestroy()
        {
            foreach (var tile in _tiles.Values)
                tile.Destroy();
            _tiles.Clear();
            if (_material != null) Destroy(_material);
            if (_globeMaterial != null) Destroy(_globeMaterial);
        }
    }
}
