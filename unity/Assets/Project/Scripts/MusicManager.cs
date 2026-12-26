using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

public class MusicManager : MonoBehaviour
{
    public static MusicManager Instance;

    [Tooltip("Folder below StreamingAssets holding the tracks")]
    public string musicFolder = "music";

    [Tooltip("Track file names inside that folder")]
    public string[] musicFiles;

    public AudioSource audioSource;

    [HideInInspector] public float volume = 1f;
    [HideInInspector] public bool isMuted = false;

    private const string VolumeKey = "MusicVolume";
    private const string MuteKey = "MusicMuted";

    private const float QuietestAudible = 0.01f;

    [Tooltip("Seconds until the next attempt after a track could not be loaded")]
    [SerializeField] private float retryDelay = 30f;

    private bool isLoading;
    private int lastTrack = -1;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.loop = false;
        audioSource.playOnAwake = false;

        volume = PlayerPrefs.HasKey(VolumeKey) ? PlayerPrefs.GetFloat(VolumeKey) : 0.5f;
        isMuted = PlayerPrefs.GetInt(MuteKey, 0) == 1;

        ApplyVolume();
    }

    private void Update()
    {
        if (!audioSource.isPlaying && !isLoading && musicFiles.Length > 0)
            StartCoroutine(LoadAndPlay(NextTrack()));
    }

    public void SetVolume(float value)
    {
        volume = Mathf.Clamp01(value);
        isMuted = false;
        Save();
    }

    public void ToggleMute()
    {
        isMuted = !isMuted;
        if (!isMuted && volume < QuietestAudible) volume = 0.2f;
        Save();
    }

    private void Save()
    {
        ApplyVolume();
        PlayerPrefs.SetFloat(VolumeKey, volume);
        PlayerPrefs.SetInt(MuteKey, isMuted ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void ApplyVolume() => audioSource.volume = isMuted ? 0f : volume;

    private string NextTrack()
    {
        int track = Random.Range(0, musicFiles.Length);
        if (track == lastTrack) track = (track + 1) % musicFiles.Length;
        lastTrack = track;
        return musicFiles[track];
    }

    private IEnumerator LoadAndPlay(string fileName)
    {
        isLoading = true;

        string url = Path.Combine(Application.streamingAssetsPath, musicFolder, fileName);
        if (!url.Contains("://"))
            url = "file://" + url;
        else
            url += "?v=" + UnityWebRequest.EscapeURL(Application.version);

        using UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(url, AudioType.MPEG);
        yield return request.SendWebRequest();

        AudioClip clip = request.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(request) : null;
        if (clip == null)
        {
            Debug.LogWarning($"MusicManager: could not load {fileName}: {request.error}");
            yield return new WaitForSecondsRealtime(retryDelay);
            isLoading = false;
            yield break;
        }

        clip.name = fileName;
        if (audioSource.clip != null) Destroy(audioSource.clip);
        audioSource.clip = clip;
        audioSource.Play();
        isLoading = false;
    }
}
