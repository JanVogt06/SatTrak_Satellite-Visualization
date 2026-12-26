using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace Geo.City
{
    public class CityTiles : MonoBehaviour
    {
        private const int Zoom = 14;
        private static readonly int CityRange = Shader.PropertyToID("_CityRange");

        [Header("References")]
        [SerializeField] private Georeference _georeference;
        [SerializeField] private Camera _camera;
        [SerializeField] private TerrainTiles _terrain;
        [SerializeField] private Shader _buildingShader;
        [SerializeField] private Shader _groundShader;

        [Header("Source")]
        [Tooltip("TileJSON that names the current OpenStreetMap vector tiles in the OpenMapTiles schema")]
        [SerializeField] private string _tileJsonUrl = "https://tiles.openfreemap.org/planet";

        [Header("Detail")]
        [Tooltip("Distance in metres up to which buildings and streets are drawn")]
        [SerializeField] private float _viewDistance = 7000f;

        [Tooltip("Height above the ground in metres above which no city detail is loaded")]
        [SerializeField] private float _maxHeight = 12000f;

        [SerializeField] private int _groundTextureSize = 1024;
        [SerializeField] private int _lightTextureSize = 512;

        [Header("Loading")]
        [SerializeField] private int _maxConcurrentTiles = 4;
        [SerializeField] private int _maxTiles = 36;

        [Tooltip("Milliseconds per frame spent on building meshes")]
        [SerializeField] private float _millisecondsPerFrame = 5f;

        [SerializeField] private float _selectionInterval = 0.25f;

        [Tooltip("Seconds until a tile that failed to load is asked for again")]
        [SerializeField] private float _retryDelay = 15f;

        private class Tile
        {
            public TerrainTileKey Key;
            public GameObject Buildings;
            public Mesh Mesh;
            public RenderTexture Ground;
            public RenderTexture Light;
            public double3 Center;
            public float LastWanted;
            public bool Ready;
            public bool Finished;
        }

        private readonly Dictionary<TerrainTileKey, Tile> _tiles = new();
        private readonly Stopwatch _frameWork = new();
        private readonly Plane[] _planes = new Plane[6];
        private Material _buildingMaterial;
        private Material _groundMaterial;
        private string _tileUrl;
        private float _nextSelection;
        private float _nextTileJson;
        private bool _requestingTileJson;
        private int _loading;
        private double4x4 _placedWith;

        private void Awake()
        {
            _buildingMaterial = new Material(_buildingShader) { name = "Buildings" };
            _groundMaterial = new Material(_groundShader) { name = "City ground" };
        }

        private void Update()
        {
            _frameWork.Reset();
            Shader.SetGlobalFloat(CityRange, _viewDistance);

            if (!_placedWith.Equals(_georeference.ecefToLocalMatrix))
            {
                _placedWith = _georeference.ecefToLocalMatrix;
                foreach (var tile in _tiles.Values) Place(tile);
            }

            if (Time.unscaledTime < _nextSelection) return;
            _nextSelection = Time.unscaledTime + _selectionInterval;

            if (_terrain.HeightAboveGround(_camera.transform.position) > _maxHeight)
            {
                foreach (var tile in _tiles.Values) Show(tile, false);
                return;
            }

            if (_tileUrl == null)
            {
                if (!_requestingTileJson && Time.unscaledTime >= _nextTileJson) StartCoroutine(RequestTileJson());
                return;
            }

            Select();
            Evict();
        }

        private void Select()
        {
            var p = _camera.transform.position;
            var camera = _georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(p.x, p.y, p.z));
            var lonLat = Wgs84.EcefToLongitudeLatitudeHeight(camera);
            var middle = TerrainTileKey.Containing(Zoom, lonLat.x, lonLat.y);
            double width = TerrainTiles.TileWidth(middle);
            int radius = (int)math.ceil(_viewDistance / width);

            GeometryUtility.CalculateFrustumPlanes(_camera, _planes);
            var wanted = new List<(TerrainTileKey key, double distance)>();

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    var key = new TerrainTileKey(Zoom, middle.X + dx, middle.Y + dy);
                    var center = TerrainTiles.TileCenterEcef(key, _terrain.GroundHeight(key));
                    double distance = math.distance(center, camera);
                    bool near = distance < _viewDistance + width * 0.7;

                    if (_tiles.TryGetValue(key, out var tile))
                    {
                        Show(tile, near);
                        if (near) tile.LastWanted = Time.unscaledTime;
                        continue;
                    }

                    if (near && IsInView(center, width)) wanted.Add((key, distance));
                }
            }

            foreach (var tile in _tiles.Values)
                if (tile.LastWanted < Time.unscaledTime - _selectionInterval * 4f) Show(tile, false);

            foreach (var (key, _) in wanted.OrderBy(w => w.distance))
            {
                if (_loading >= _maxConcurrentTiles) return;
                if (!_terrain.TryGetReady(key, out _)) continue;

                var tile = new Tile { Key = key, LastWanted = Time.unscaledTime };
                _tiles[key] = tile;
                StartCoroutine(Load(tile));
            }
        }

        private bool IsInView(double3 center, double width)
        {
            var local = _georeference.TransformEarthCenteredEarthFixedPositionToUnity(center);
            var bounds = new Bounds(new Vector3((float)local.x, (float)local.y, (float)local.z), Vector3.one * (float)(width * 1.5));
            return GeometryUtility.TestPlanesAABB(_planes, bounds);
        }

        private IEnumerator RequestTileJson()
        {
            _requestingTileJson = true;
            using var request = UnityWebRequest.Get(_tileJsonUrl);
            yield return request.SendWebRequest();
            _requestingTileJson = false;

            if (request.result == UnityWebRequest.Result.Success)
            {
                var tileJson = JsonUtility.FromJson<TileJson>(request.downloadHandler.text);
                if (tileJson?.tiles is { Length: > 0 }) _tileUrl = tileJson.tiles[0];
            }

            if (_tileUrl != null) yield break;
            _nextTileJson = Time.unscaledTime + 30f;
            Debug.LogWarning($"[CityTiles] No building data available: {request.error}");
        }

        [System.Serializable]
        private class TileJson
        {
            public string[] tiles;
        }

        private IEnumerator Load(Tile tile)
        {
            _loading++;
            using var request = UnityWebRequest.Get(tile.Key.Format(_tileUrl));
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                _loading--;
                yield return new WaitForSecondsRealtime(_retryDelay);
                _tiles.Remove(tile.Key);
                yield break;
            }

            if (request.downloadHandler.data is not { Length: > 0 })
            {
                _loading--;
                tile.Finished = true;
                yield break;
            }

            VectorTile vector;
            try
            {
                vector = VectorTile.Parse(request.downloadHandler.data);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[CityTiles] Could not read {tile.Key}: {e.Message}");
                _loading--;
                tile.Finished = true;
                yield break;
            }

            yield return BuildGround(tile, vector);
            yield return BuildBuildings(tile, vector);
            _loading--;
            tile.Finished = true;
        }

        private bool TimeIsUp()
        {
            if (!_frameWork.IsRunning) _frameWork.Start();
            return _frameWork.Elapsed.TotalMilliseconds > _millisecondsPerFrame;
        }

        private IEnumerator BuildGround(Tile tile, VectorTile vector)
        {
            var ground = new GroundMesh((float)TerrainTiles.TileWidth(tile.Key));
            foreach (int _ in ground.Add(vector))
                if (TimeIsUp()) yield return null;

            var mesh = ground.ToMesh();
            tile.Ground = Texture(_groundTextureSize, RenderTextureFormat.ARGB32);
            tile.Light = Texture(_lightTextureSize, RenderTextureFormat.R8);
            Draw(mesh, 0, tile.Ground);
            Draw(mesh, 1, tile.Light);
            Destroy(mesh);
            tile.Ready = true;
            Show(tile, true);
        }

        private void Draw(Mesh mesh, int part, RenderTexture target)
        {
            var multisampled = RenderTexture.GetTemporary(target.width, target.height, 0, target.format, RenderTextureReadWrite.Linear, 4);
            using var commands = new CommandBuffer { name = "City ground" };
            commands.SetRenderTarget(multisampled);
            commands.ClearRenderTarget(false, true, Color.clear);
            commands.DrawMesh(mesh, Matrix4x4.identity, _groundMaterial, part, part);
            commands.Blit(multisampled, target);
            Graphics.ExecuteCommandBuffer(commands);
            RenderTexture.ReleaseTemporary(multisampled);
            target.GenerateMips();
        }

        private static RenderTexture Texture(int size, RenderTextureFormat format)
        {
            var texture = new RenderTexture(size, size, 0, format, RenderTextureReadWrite.Linear)
            {
                useMipMap = true,
                autoGenerateMips = false,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 8
            };
            texture.Create();
            return texture;
        }

        private IEnumerator BuildBuildings(Tile tile, VectorTile vector)
        {
            if (!_terrain.TryGetReady(tile.Key, out var terrain)) yield break;

            var centerLonLat = tile.Key.LongitudeLatitude(0.5, 0.5);
            tile.Center = Wgs84.LongitudeLatitudeHeightToEcef(new double3(centerLonLat, 0.0));
            float width = (float)TerrainTiles.TileWidth(tile.Key);

            var buildings = new BuildingMesh(
                point => new float2((point.x - 0.5f) * width, (0.5f - point.y) * width),
                point => terrain.SampleHeight(point.x, point.y));

            var rings = new List<List<float2>>();
            var origin = new float2(tile.Key.X % 1024, tile.Key.Y % 1024);

            foreach (var feature in vector.Features("building"))
            {
                if (feature.Shape != VectorTile.Shape.Polygon || feature.Flag("hide_3d")) continue;

                float height = feature.Number("render_height", 5f);
                float minHeight = feature.Number("render_min_height", 0f);
                string colour = feature.Text("colour");
                feature.ReadParts(rings);

                foreach (var polygon in Polygon.Group(rings))
                {
                    if (polygon[0].All(p => p.x < 0f || p.x > 1f || p.y < 0f || p.y > 1f)) continue;
                    var corner = (int2)math.round((origin + polygon[0][0]) * 4096f);
                    buildings.Add(polygon, height, minHeight, colour, math.hash(corner));
                    if (TimeIsUp()) yield return null;
                }
            }

            if (buildings.IsEmpty) yield break;

            tile.Mesh = buildings.ToMesh($"Buildings {tile.Key}");
            tile.Buildings = new GameObject($"Buildings {tile.Key}", typeof(MeshFilter), typeof(MeshRenderer));
            tile.Buildings.transform.SetParent(transform, false);
            tile.Buildings.GetComponent<MeshFilter>().sharedMesh = tile.Mesh;

            var renderer = tile.Buildings.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _buildingMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Place(tile);
        }

        private void Place(Tile tile)
        {
            if (tile.Buildings == null) return;

            var frame = Wgs84.EastUpNorthToEcef(tile.Center, Wgs84.EcefToLongitudeLatitudeHeight(tile.Center), 1.0);
            var position = _georeference.TransformEarthCenteredEarthFixedPositionToUnity(tile.Center);
            tile.Buildings.transform.SetPositionAndRotation(
                new Vector3((float)position.x, (float)position.y, (float)position.z),
                Quaternion.LookRotation(GlobePose.ToUnity(_georeference, frame.c2.xyz), GlobePose.ToUnity(_georeference, frame.c1.xyz)));
        }

        private void Show(Tile tile, bool visible)
        {
            if (tile.Buildings != null && tile.Buildings.activeSelf != visible) tile.Buildings.SetActive(visible);
            if (tile.Ready && _terrain.TryGetReady(tile.Key, out var terrain))
                terrain.SetDetail(visible ? tile.Ground : null, tile.Light);
        }

        private void Evict()
        {
            if (_tiles.Count <= _maxTiles) return;

            foreach (var tile in _tiles.Values
                         .Where(t => t.Finished && t.LastWanted < Time.unscaledTime - 5f)
                         .OrderBy(t => t.LastWanted).Take(_tiles.Count - _maxTiles).ToList())
            {
                Show(tile, false);
                Release(tile);
                _tiles.Remove(tile.Key);
            }
        }

        private static void Release(Tile tile)
        {
            if (tile.Buildings != null) Destroy(tile.Buildings);
            if (tile.Mesh != null) Destroy(tile.Mesh);
            if (tile.Ground != null) Destroy(tile.Ground);
            if (tile.Light != null) Destroy(tile.Light);
        }

        private void OnDestroy()
        {
            foreach (var tile in _tiles.Values) Release(tile);
            _tiles.Clear();
            Destroy(_buildingMaterial);
            Destroy(_groundMaterial);
        }
    }
}
