using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using GLTFast.Logging;
using UnityEngine;
using UnityEngine.Networking;

public static class ModelLibrary
{
    private static readonly Dictionary<string, Task<GameObject>> Templates = new();
    private static readonly List<GltfImport> Imports = new();
    private static Transform _root;

    public static Task<GameObject> Get(string file)
    {
        if (string.IsNullOrEmpty(file)) return Task.FromResult<GameObject>(null);
        if (!Templates.TryGetValue(file, out var template))
        {
            template = Load(file);
            Templates[file] = template;
        }

        return template;
    }

    public static async Task<GameObject> Instantiate(string file, Transform parent)
    {
        var template = await Get(file);
        if (template == null || parent == null) return null;
        return Object.Instantiate(template, parent, false);
    }

    public static string Url(string file)
    {
        var url = Path.Combine(Application.streamingAssetsPath, file);
        return url.Contains("://") ? url + "?v=" + UnityWebRequest.EscapeURL(Application.version) : url;
    }

    private static async Task<GameObject> Load(string file)
    {
        var url = Url(file);
        var import = new GltfImport(deferAgent: new UninterruptedDeferAgent(), logger: new ConsoleLogger());

        if (_root == null)
        {
            var root = new GameObject("ModelLibrary");
            root.SetActive(false);
            Object.DontDestroyOnLoad(root);
            _root = root.transform;
        }

        var template = new GameObject(Path.GetFileNameWithoutExtension(file));
        template.transform.SetParent(_root, false);

        if (!await import.Load(url) || !await import.InstantiateMainSceneAsync(template.transform))
        {
            Debug.LogError($"[ModelLibrary] Could not load {url}");
            import.Dispose();
            Object.Destroy(template);
            Templates.Remove(file);
            return null;
        }

        foreach (var renderer in template.GetComponentsInChildren<Renderer>(true))
        foreach (var material in renderer.sharedMaterials)
            if (material != null)
                material.enableInstancing = true;

        Imports.Add(import);
        Debug.Log($"[ModelLibrary] Loaded {file}");
        return template;
    }
}
