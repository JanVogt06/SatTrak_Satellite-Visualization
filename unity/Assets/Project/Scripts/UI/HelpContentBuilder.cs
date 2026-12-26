using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Text.RegularExpressions;
using System.IO;

public class HelpContentBuilder : MonoBehaviour
{

    [Header("Container")]
    [SerializeField] private Transform contentRoot;

    [Header("Markdown Asset")]
    [SerializeField] private TextAsset markdownFile;

    [Header("Prefabs")]
    [SerializeField] private GameObject h1Prefab;
    [SerializeField] private GameObject h2Prefab;
    [SerializeField] private GameObject h3Prefab;
    [SerializeField] private GameObject bodyPrefab;
    [SerializeField] private GameObject imagePrefab;

    [Header("Spacers")]
    [SerializeField] private float spacerHeight = 12f;
    [SerializeField] private float bottomSpacerHeight = 80f;

    readonly Regex h1Rx     = new(@"^#\s+(.*)");
    readonly Regex h2Rx     = new(@"^##\s+(.*)");
    readonly Regex h3Rx     = new(@"^###\s+(.*)");
    readonly Regex imageRx  = new(@"!\[[^\]]*]\(([^)]+)\)");
    readonly Regex bulletRx = new(@"^(\s*)([-+*])\s+(.*)");
    readonly Regex boldRx   = new(@"\*\*(.+?)\*\*");
    readonly Regex italicRx = new(@"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)|_(.+?)_");

    const string imageFolder = "HelpImages";

    void Start() => Build();

    void Build()
    {
        if (!markdownFile) { Debug.LogError($"{name}: no markdown file assigned"); return; }

        foreach (string raw in markdownFile.text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');

            if (line.Trim() == "\\")
            {
                AddSpacer(spacerHeight);
                continue;
            }

            if (h1Rx.IsMatch(line))
            {
                InstantiateTMP(h1Prefab, h1Rx.Match(line).Groups[1].Value.Trim());
                continue;
            }

            if (h2Rx.IsMatch(line))
            {
                InstantiateTMP(h2Prefab, h2Rx.Match(line).Groups[1].Value.Trim());
                continue;
            }

            if (h3Rx.IsMatch(line))
            {
                InstantiateTMP(h3Prefab, h3Rx.Match(line).Groups[1].Value.Trim());
                continue;
            }

            if (imageRx.IsMatch(line))
            {
                string shortName = Path.GetFileNameWithoutExtension(
                                    imageRx.Match(line).Groups[1].Value.Trim());
                TryInstantiateImage(shortName);
                continue;
            }

            if (bulletRx.IsMatch(line))
            {
                var m = bulletRx.Match(line);
                int indent = m.Groups[1].Value.Replace("\t", "    ").Length * 2;
                string txt = $"<indent={indent}>• {ParseInline(m.Groups[3].Value)}";
                InstantiateTMP(bodyPrefab, txt);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(line))
            {
                InstantiateTMP(bodyPrefab, ParseInline(line));
            }
        }

        AddSpacer(bottomSpacerHeight);
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot as RectTransform);
    }

    void InstantiateTMP(GameObject prefab, string text) =>
        Instantiate(prefab, contentRoot).GetComponent<TMP_Text>().text = text;

    void TryInstantiateImage(string shortName)
    {
        Sprite spr = Resources.Load<Sprite>($"{imageFolder}/{shortName}");
        if (spr)
        {
            var go = Instantiate(imagePrefab, contentRoot);
            go.GetComponent<Image>().sprite = spr;
        }
        else
        {
            InstantiateTMP(bodyPrefab,
                $"<i>[Image <b>{shortName}.png</b> not found]</i>");
        }
    }

    void AddSpacer(float height)
    {
        var space = new GameObject("Spacer", typeof(LayoutElement));
        space.transform.SetParent(contentRoot, false);
        var le = space.GetComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = height;
    }

    string ParseInline(string s)
    {
        s = boldRx.Replace(s, "<b>$1</b>");
        return italicRx.Replace(s, m =>
            $"<i>{(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)}</i>");
    }
}
