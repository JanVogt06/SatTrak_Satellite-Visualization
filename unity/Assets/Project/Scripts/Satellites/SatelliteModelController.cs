using UnityEngine;

namespace Satellites
{
    public class SatelliteModelController : MonoBehaviour
    {
        [Header("References")]
        public ViewModeController zoomController;

        [Header("Settings")]
        [Tooltip("FOV threshold for switching modes")]
        public float fovThreshold = 70f;

        [Header("Earth Mode")]
        [Tooltip("Camera distance in metres beyond which the simplified shape replaces the full model in earth mode")]
        public float fullModelDistance = 400000f;

        [Tooltip("Largest extent in metres in earth mode")]
        public float earthModeSize = 40000f;

        [Tooltip("Largest extent in metres in earth mode of the ISS and the famous satellites")]
        public float specialEarthModeSize = 100000f;

        [Header("Space Mode")]
        [Tooltip("Size of the ISS model in space mode relative to the satellite's own scale")]
        public float issSpaceSize = 150f;

        [Tooltip("Self-illumination of the ISS model in space mode, so it stays visible on the night side")]
        public Color issSpaceGlow = new(0.45f, 0.45f, 0.45f);

        private static readonly int EmissiveFactor = Shader.PropertyToID("emissiveFactor");
        private MaterialPropertyBlock _glow;

        private GameObject _modelInstance;
        private float _modelExtent;
        private bool _lastMode;
        private bool _lastModelVisible;
        private bool _lastShown;

        private bool _isISS;
        private bool _isSpecial;

        private string _modelFile;
        private bool _loading;

        [Header("Highlight")]
        public Material highlightMaterial;

        private GameObject _highlightShell;

        void Start()
        {
            UpdateVisibility();
        }

        public string ModelFile => _modelFile;
        public bool IsSpecial => _isSpecial;
        public float EarthModeSize => _isSpecial ? specialEarthModeSize : earthModeSize;
        public bool ShowsModel => _modelInstance != null && _lastShown;

        private float ModelDistance => fullModelDistance * EarthModeSize / earthModeSize;

        public bool IsEarthMode => zoomController && zoomController.targetCamera &&
                                   zoomController.targetCamera.fieldOfView < fovThreshold;

        public void Refresh()
        {
            if (!zoomController || !zoomController.targetCamera) return;
            var camera = zoomController.targetCamera;
            bool isEarthMode = camera.fieldOfView < fovThreshold;
            float sqrDistance = (camera.transform.position - transform.position).sqrMagnitude;
            bool modelVisible = isEarthMode && sqrDistance < ModelDistance * ModelDistance;
            if (isEarthMode == _lastMode && modelVisible == _lastModelVisible) return;
            UpdateVisibility();
        }

        public void SetHighlight(bool state)
        {

            if (_highlightShell == null) CreateHighlightShell();
            _highlightShell.SetActive(state);
        }

        private void CreateHighlightShell()
        {
            _highlightShell = Primitives.Sphere("HighlightShell");
            _highlightShell.transform.SetParent(transform, false);

            _highlightShell.transform.localScale = Vector3.one * 10f;

            var mr = _highlightShell.GetComponent<MeshRenderer>();
            mr.sharedMaterial = highlightMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.material.renderQueue = 3100;

            _highlightShell.SetActive(false);
        }

        public bool SetModel(string modelFile, bool isSpecial)
        {
            _isSpecial = isSpecial;

            var satellite = GetComponentInParent<Satellite>();
            _isISS = satellite != null && satellite.IsISS;

            _modelFile = modelFile;
            return !string.IsNullOrEmpty(_modelFile);
        }

        private async void LoadModel()
        {
            _loading = true;
            var instance = await ModelLibrary.Instantiate(_modelFile, transform);
            if (instance == null) return;
            if (this == null)
            {
                Destroy(instance);
                return;
            }

            _modelInstance = instance;
            _modelInstance.transform.localPosition = Vector3.zero;
            _modelInstance.transform.localRotation = Quaternion.identity;
            MeasureModel();
            UpdateVisibility();
        }

        private void MeasureModel()
        {
            var filters = _modelInstance.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length == 0) return;

            Bounds bounds = default;
            bool any = false;
            foreach (var filter in filters)
            {
                if (filter.sharedMesh == null) continue;
                var local = filter.sharedMesh.bounds;
                var matrix = filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
                    if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                    else bounds.Encapsulate(point);
                }
            }
            if (!any) return;

            _modelExtent = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        }

        private void ApplyModelLook(bool isEarthMode)
        {
            if (_modelExtent <= 0) return;
            float targetSize = !isEarthMode ? issSpaceSize * transform.lossyScale.x
                : EarthModeSize;
            _modelInstance.transform.localScale = Vector3.one * (targetSize / _modelExtent);

            if (!_isISS) return;
            if (_glow == null)
            {
                _glow = new MaterialPropertyBlock();
                _glow.SetColor(EmissiveFactor, issSpaceGlow);
            }
            foreach (var renderer in _modelInstance.GetComponentsInChildren<Renderer>(true))
                renderer.SetPropertyBlock(isEarthMode ? null : _glow);
        }

        private void UpdateVisibility()
        {
            var camera = zoomController ? zoomController.targetCamera : null;
            bool isEarthMode = camera && camera.fieldOfView < fovThreshold;
            bool modelVisible = isEarthMode &&
                                (camera.transform.position - transform.position).sqrMagnitude <
                                ModelDistance * ModelDistance;

            bool showModel = modelVisible || (_isISS && !isEarthMode);
            _lastShown = showModel;

            if (_modelInstance != null)
            {
                _modelInstance.SetActive(showModel);
                ApplyModelLook(isEarthMode);
            }
            else if (showModel && !_loading && !string.IsNullOrEmpty(_modelFile))
                LoadModel();
            _lastMode = isEarthMode;
            _lastModelVisible = modelVisible;
        }

        void OnDestroy()
        {
            if (_modelInstance != null)
                Destroy(_modelInstance);
        }
    }

}
