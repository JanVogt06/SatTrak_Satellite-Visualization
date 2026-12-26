using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

public static class CitySearch
{
    private const string Accented =
        "àáâãäåāăąǎ|çćĉċč|ďđð|èéêëēĕėęě|ĝğġģ|ĥħḩḥ|ìíîïĩīĭįıǐ|ĵ|ķ|ĺļľŀł|ñńņňŋ|òóôõöøōŏőơǒ|ŕŗř|śŝşšșṣ|ţťŧțṭ|ùúûüũūŭůűųưǔ|ŵ|ýÿŷ|źżžẓ";

    private const string Plain = "acdeghijklnorstuwyz";

    private static readonly Dictionary<char, string> Folds = BuildFolds();

    public static string Fold(string text)
    {
        var result = new StringBuilder(text.Length + 4);
        foreach (char c in text.ToLowerInvariant())
        {
            if (c < 128) result.Append(c);
            else if (Folds.TryGetValue(c, out var plain)) result.Append(plain);
            else result.Append(c);
        }

        return result.ToString().Trim();
    }

    public static List<LocationEntry> Find(List<LocationEntry> cities, string query)
    {
        string folded = Fold(query);
        if (folded.Length == 0) return cities;

        var ranked = new List<LocationEntry>[4];
        for (int i = 0; i < ranked.Length; i++) ranked[i] = new List<LocationEntry>();

        string[] words = folded.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var city in cities)
        {
            int rank = Rank(city.searchKey, folded);
            if (rank < 0 && words.Length > 1 && MatchesWithRegion(city, words)) rank = 1;
            if (rank >= 0) ranked[rank].Add(city);
        }

        return ranked.SelectMany(r => r).ToList();
    }

    private static int Rank(string key, string query)
    {
        int best = -1;
        for (int at = key.IndexOf(query, StringComparison.Ordinal); at >= 0;
             at = key.IndexOf(query, at + 1, StringComparison.Ordinal))
        {
            char before = key[Math.Max(at - 1, 0)];
            int end = at + query.Length;
            int rank = before == '|'
                ? end == key.Length || key[end] == '|' ? 0 : 1
                : char.IsLetterOrDigit(before) ? 3 : 2;

            if (rank == 0) return 0;
            if (best < 0 || rank < best) best = rank;
        }

        return best;
    }

    private static bool MatchesWithRegion(LocationEntry city, string[] words)
    {
        if (city.searchKey.IndexOf(words[0], StringComparison.Ordinal) < 0) return false;

        string region = Fold(city.germanRegion + " " + city.englishRegion);
        return words.All(w => city.searchKey.IndexOf(w, StringComparison.Ordinal) >= 0
                              || region.IndexOf(w, StringComparison.Ordinal) >= 0);
    }

    private static Dictionary<char, string> BuildFolds()
    {
        var folds = new Dictionary<char, string>
        {
            { 'ß', "ss" }, { 'æ', "ae" }, { 'œ', "oe" }, { 'þ', "th" }, { '’', "'" }, { '‘', "'" }, { '–', "-" }
        };

        string[] groups = Accented.Split('|');
        for (int i = 0; i < groups.Length; i++)
            foreach (char c in groups[i])
                folds[c] = Plain[i].ToString();

        return folds;
    }
}
