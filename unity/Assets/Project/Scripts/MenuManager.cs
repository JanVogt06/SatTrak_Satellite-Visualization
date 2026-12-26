using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

public class MenuManager : MonoBehaviour
{
    public GameObject mainMenu;
    public GameObject settingsMenu;
    public GameObject creditsMenu;

    public Slider volumeSlider;
    public TextMeshProUGUI volumeText;
    public Button muteButton;
    public Image muteButtonImage;
    public Sprite muteOnSprite;
    public Sprite muteOffSprite;

    public TMP_Dropdown qualityDropdown;
    public TMP_Dropdown resolutionDropdown;

    [Tooltip("Hidden in the browser, where the page decides about size and closing")]
    public GameObject[] desktopOnly;

    private Resolution[] resolutions;
    private List<string> resolutionOptions = new();
    private int currentResolutionIndex = 0;

    private MusicManager musicManager => MusicManager.Instance;

    public Toggle showFpsToggle;
    private const string PrefKey = "ShowFPS";

    public TMP_Dropdown languageDropdown;

    [Tooltip("Shows the build version, which BuildWebGL takes from the release tag")]
    public TMP_Text versionText;
    private const string QualityKey = "QualityLevel";

    private string tableName = "MainMenuTable";
    private string englishKey = "EnglishLbl";
    private string germanKey = "GermanLbl";

    void Start()
    {
        if (versionText != null)
            versionText.text = $"Version {Application.version}";

        foreach (var item in desktopOnly)
            item.SetActive(Application.platform != RuntimePlatform.WebGLPlayer);

        showFpsToggle.isOn = PlayerPrefs.GetInt(PrefKey, 0) == 1;

        showFpsToggle.onValueChanged.AddListener(OnToggleChanged);

        InitializeLanguageDropdown();

        InitializeQualityDropdown();
        if (Application.platform != RuntimePlatform.WebGLPlayer) InitializeResolutionDropdown();

        settingsMenu.GetComponentInChildren<CrosshairSelector>(true).ApplySaved();
        UpdateAudioUI();
        BindEvents();
        OpenMainMenu();
    }

    private void OnDestroy() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;

    private void OnLocaleChanged(Locale locale) => StartCoroutine(RefreshLocalizedDropdowns());

    void Awake()
    {
        if (PlayerPrefs.HasKey(QualityKey)) QualitySettings.SetQualityLevel(PlayerPrefs.GetInt(QualityKey), true);
        StartCoroutine(ApplySavedLocale());
    }

    private IEnumerator ApplySavedLocale()
    {
        float deadline = Time.realtimeSinceStartup + 15f;

        if (LocalizationSettings.AvailableLocales is IPreloadRequired provider)
        {
            while (!provider.PreloadOperation.IsDone && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        ApplyLocale(LanguageSetting.Index);

        yield return RefreshLocalizedDropdowns();

        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
    }

    private IEnumerator RefreshLocalizedDropdowns()
    {
        yield return UpdateLanguageDropdown();
        yield return UpdateQualityDropdown();
    }

    private IEnumerator UpdateQualityDropdown()
    {
        var opts = new List<TMP_Dropdown.OptionData>();

        string[] keys = { "QL_Performance", "QL_Balanced", "QL_HighQuality" };

        for (int i = 0; i < keys.Length; i++)
        {
            var op = LocalizationSettings.StringDatabase.GetLocalizedStringAsync("MainMenuTable", keys[i]);
            yield return op;

            string label = op.Status == AsyncOperationStatus.Succeeded ? op.Result : null;
            if (string.IsNullOrEmpty(label)) label = QualitySettings.names[i];
            opts.Add(new TMP_Dropdown.OptionData(label));
        }

        qualityDropdown.options = opts;
        qualityDropdown.SetValueWithoutNotify(QualitySettings.GetQualityLevel());
        qualityDropdown.RefreshShownValue();
    }

    private IEnumerator UpdateLanguageDropdown()
    {
        var opts = new List<TMP_Dropdown.OptionData>();

        foreach (string key in new[] { englishKey, germanKey })
        {
            var op = LocalizationSettings.StringDatabase.GetLocalizedStringAsync(tableName, key);
            yield return op;

            string label = op.Status == AsyncOperationStatus.Succeeded ? op.Result : null;
            opts.Add(new TMP_Dropdown.OptionData(string.IsNullOrEmpty(label) ? key : label));
        }

        languageDropdown.options = opts;
        languageDropdown.SetValueWithoutNotify(LanguageSetting.Index);
        languageDropdown.RefreshShownValue();
    }

    void InitializeLanguageDropdown()
    {
        languageDropdown.onValueChanged.AddListener(OnLanguageChanged);
    }

    private void OnLanguageChanged(int index)
    {
        LanguageSetting.Index = index;
        ApplyLocale(index);
    }

    private static void ApplyLocale(int index)
    {
        if (index < 0 || index >= LanguageSetting.Codes.Length) return;

        foreach (Locale known in LocalizationSettings.AvailableLocales.Locales)
        {
            if (known.Identifier.Code.StartsWith(LanguageSetting.Codes[index]))
            {
                LocalizationSettings.SelectedLocale = known;
                return;
            }
        }

        LocalizationSettings.SelectedLocale = Locale.CreateLocale(LanguageSetting.Codes[index]);
    }

    void BindEvents()
    {
        volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
        muteButton.onClick.AddListener(OnMuteClicked);
    }

    public void CloseGame()
    {
        Application.Quit();
    }

    private static void OnToggleChanged(bool value)
    {
        PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
        PlayerPrefs.Save();
    }

    public void OnVolumeChanged(float value)
    {
        musicManager.SetVolume(value);
        UpdateAudioUI();
    }

    public void OnMuteClicked()
    {
        musicManager.ToggleMute();
        UpdateAudioUI();
    }

    public void UpdateAudioUI()
    {
        float vol = musicManager.isMuted ? 0f : musicManager.volume;

        volumeSlider.SetValueWithoutNotify(vol);

        volumeText.text = Mathf.RoundToInt(vol * 100f) + "%";

        bool muted = musicManager.isMuted;

        muteButtonImage.sprite = muted ? muteOffSprite : muteOnSprite;
        muteButtonImage.color = muted ? new Color(1f, 0.706f, 0f) : Color.white;

        UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
    }

    public void OpenMainMenu()
    {
        mainMenu.SetActive(true);
        settingsMenu.SetActive(false);
        creditsMenu.SetActive(false);
    }

    public void OpenMainMenuFromCredits()
    {
        settingsMenu.SetActive(false);
        creditsMenu.SetActive(false);

        StartCoroutine(OpenMainMenuDelay());
    }

    public void OpenSettingsMenu()
    {
        mainMenu.SetActive(false);
        creditsMenu.SetActive(false);
        settingsMenu.SetActive(true);
        UpdateAudioUI();
    }

    public void OpenCreditsMenu()
    {
        mainMenu.SetActive(false);
        settingsMenu.SetActive(false);
        StartCoroutine(OpenCreditsDelay());
    }

    public IEnumerator OpenCreditsDelay()
    {
        yield return new WaitForSeconds(4f);
        creditsMenu.SetActive(true);
    }

    public IEnumerator OpenMainMenuDelay()
    {
        yield return new WaitForSeconds(4f);
        mainMenu.SetActive(true);
    }

    void InitializeQualityDropdown()
    {
        qualityDropdown.onValueChanged.AddListener(SetQualityLevel);
    }

    void SetQualityLevel(int index)
    {
        QualitySettings.SetQualityLevel(index, true);
        PlayerPrefs.SetInt(QualityKey, index);
        PlayerPrefs.Save();
    }

    void InitializeResolutionDropdown()
    {
        resolutionDropdown.ClearOptions();
        resolutions = Screen.resolutions;
        resolutionOptions.Clear();

        if (resolutions.Length == 0)
            resolutions = new[] { Screen.currentResolution };


        for (int i = 0; i < resolutions.Length; i++)
        {
            Resolution res = resolutions[i];
            string option = $"{res.width}x{res.height} @ {Mathf.RoundToInt((float)res.refreshRateRatio.value)}Hz";
            resolutionOptions.Add(option);

            if (res.width == Screen.currentResolution.width &&
                res.height == Screen.currentResolution.height &&
                Mathf.Approximately((float)res.refreshRateRatio.value, (float)Screen.currentResolution.refreshRateRatio.value))
            {
                currentResolutionIndex = i;
            }
        }

        resolutionDropdown.AddOptions(resolutionOptions);
        resolutionDropdown.value = currentResolutionIndex;
        resolutionDropdown.RefreshShownValue();

        resolutionDropdown.onValueChanged.AddListener(SetResolution);
    }

    void SetResolution(int index)
    {
        Resolution res = resolutions[index];
        Screen.SetResolution(res.width, res.height, FullScreenMode.FullScreenWindow, res.refreshRateRatio);
    }

    public void LoadGame()
    {
        SceneSwitcher.Instance.SwitchScene("GameScene");
    }
}
