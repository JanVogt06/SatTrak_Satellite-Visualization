using UnityEngine;

public static class LanguageSetting
{
    private const string Key = "LocaleIndex";

    public static readonly string[] Codes = { "en", "de" };

    public static int Index
    {
        get => PlayerPrefs.GetInt(Key, Application.systemLanguage == SystemLanguage.German ? 1 : 0);
        set
        {
            PlayerPrefs.SetInt(Key, value);
            PlayerPrefs.Save();
        }
    }

    public static bool IsGerman => Index == 1;
}
