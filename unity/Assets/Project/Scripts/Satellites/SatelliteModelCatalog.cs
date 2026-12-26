using System;
using System.Collections.Generic;

namespace Satellites
{
    [Serializable]
    public struct SatelliteModelRule
    {
        public string namePrefix;
        public string modelFile;
    }

    public class SatelliteModelCatalog
    {
        private readonly SatelliteModelRule[] _rules;
        private readonly string[] _others;
        private readonly Dictionary<int, string> _byNoradId;

        public SatelliteModelCatalog(SatelliteModelRule[] rules, string[] others, Dictionary<int, string> byNoradId)
        {
            _rules = rules;
            _others = others;
            _byNoradId = byNoradId;
        }

        public string ModelFor(int noradId, string name)
        {
            if (_byNoradId.TryGetValue(noradId, out string own) && !string.IsNullOrEmpty(own)) return own;

            foreach (var rule in _rules)
                if (name.StartsWith(rule.namePrefix, StringComparison.OrdinalIgnoreCase)) return rule.modelFile;

            return _others.Length == 0 ? null : _others[StableHash(Family(name)) % (uint)_others.Length];
        }

        private static string Family(string name)
        {
            int length = 0;
            while (length < name.Length && char.IsLetter(name[length])) length++;
            return length > 1 ? name.Substring(0, length) : name;
        }

        private static uint StableHash(string text)
        {
            uint hash = 2166136261;
            foreach (char letter in text) hash = (hash ^ letter) * 16777619;
            return hash;
        }
    }
}
