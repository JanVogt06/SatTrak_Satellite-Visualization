using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

public static class GameText
{
    private const string Table = "GameScene";

    public static IFormatProvider Culture =>
        LocalizationSettings.SelectedLocale != null && LocalizationSettings.SelectedLocale.Identifier.CultureInfo != null
            ? LocalizationSettings.SelectedLocale.Identifier.CultureInfo
            : CultureInfo.InvariantCulture;

    public static string Get(string key, params object[] args) =>
        LocalizationSettings.StringDatabase.GetLocalizedString(Table, key, args);

    public static IEnumerator Load(string key, Action<string> onLoaded)
    {
        var loading = LocalizationSettings.StringDatabase.GetLocalizedStringAsync(Table, key);
        yield return loading;
        string text = loading.Status == AsyncOperationStatus.Succeeded ? loading.Result : null;
        onLoaded(string.IsNullOrEmpty(text) ? key : text);
    }

    public static string Digits(string text) => Regex.Replace(text, @"\d+", "<mspace=0.56em>$0</mspace>");

    public static string Number(double value, string format) => value.ToString(format, Culture);

    public static IEnumerator Fill(TMP_Dropdown dropdown, params string[] keys)
    {
        var options = new List<TMP_Dropdown.OptionData>();

        foreach (string key in keys)
            yield return Load(key, text => options.Add(new TMP_Dropdown.OptionData(text)));

        dropdown.options = options;
        dropdown.RefreshShownValue();
    }
}
