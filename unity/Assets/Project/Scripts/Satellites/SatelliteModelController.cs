using UnityEngine;
using System.Collections.Generic;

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
        [Tooltip("Camera distance in metres beyond which the model is hidden in earth mode")]
        public float earthModeModelDistance = 2000000f;

        [Header("Space Mode")]
        [Tooltip("Sphere size in space mode")]
        public float sphereSize = 20000f;

        private GameObject _modelInstance;
        private GameObject _spaceSphere;
        private bool _lastMode;
        private bool _lastModelVisible;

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

        public bool IsEarthMode => zoomController && zoomController.targetCamera &&
                                   zoomController.targetCamera.fieldOfView < fovThreshold;

        public void Refresh()
        {
            if (!zoomController || !zoomController.targetCamera) return;
            var camera = zoomController.targetCamera;
            bool isEarthMode = camera.fieldOfView < fovThreshold;
            float sqrDistance = (camera.transform.position - transform.position).sqrMagnitude;
            bool modelVisible = isEarthMode && sqrDistance < earthModeModelDistance * earthModeModelDistance;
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

        public bool SetModel(string[] modelFiles, bool isSpecial = false, string specialModelFile = null)
        {
            _isSpecial = isSpecial;

            var satellite = GetComponentInParent<Satellite>();
            _isISS = satellite != null && satellite.IsISS;

            _modelFile = isSpecial && !string.IsNullOrEmpty(specialModelFile)
                ? specialModelFile
                : modelFiles != null && modelFiles.Length > 0 ? modelFiles[Random.Range(0, modelFiles.Length)] : null;

            CreateOrUpdateSpaceSphere();
            return _modelFile != null;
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
            NormalizeSatelliteSize();
            UpdateVisibility();
        }

        private void CreateOrUpdateSpaceSphere()
        {

            if (_spaceSphere != null)
            {
                Destroy(_spaceSphere);
            }

            if (!_isISS) return;

            _spaceSphere = Primitives.Sphere("SpaceSphere", 8);
            _spaceSphere.transform.SetParent(transform);
            _spaceSphere.transform.localPosition = Vector3.zero;

            _spaceSphere.transform.localScale = Vector3.one * 50f;

            Material issMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            issMaterial.color = Color.yellow;
            issMaterial.EnableKeyword("_EMISSION");
            issMaterial.SetColor("_EmissionColor", Color.yellow * 0.5f);
            _spaceSphere.GetComponent<MeshRenderer>().sharedMaterial = issMaterial;

            bool isEarthMode = zoomController && zoomController.targetCamera &&
                               zoomController.targetCamera.fieldOfView < fovThreshold;
            _spaceSphere.SetActive(!isEarthMode);
        }

        private void NormalizeSatelliteSize()
        {

            float targetSize = (_isISS || _isSpecial) ? 100000f : 40000f;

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

            float maxDimension = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (maxDimension > 0)
            {
                float scaleFactor = targetSize / maxDimension;
                _modelInstance.transform.localScale = Vector3.one * scaleFactor;
            }
        }

        private void UpdateVisibility()
        {
            var camera = zoomController ? zoomController.targetCamera : null;
            bool isEarthMode = camera && camera.fieldOfView < fovThreshold;
            bool modelVisible = isEarthMode &&
                                (camera.transform.position - transform.position).sqrMagnitude <
                                earthModeModelDistance * earthModeModelDistance;

            if (_modelInstance != null)
                _modelInstance.SetActive(modelVisible);
            else if (modelVisible && !_loading && _modelFile != null)
                LoadModel();

            if (_spaceSphere != null)
                _spaceSphere.SetActive(!isEarthMode);
            _lastMode = isEarthMode;
            _lastModelVisible = modelVisible;
        }

        void OnDestroy()
        {
            if (_modelInstance != null)
                Destroy(_modelInstance);
            if (_spaceSphere != null)
                Destroy(_spaceSphere);
        }
    }

}
