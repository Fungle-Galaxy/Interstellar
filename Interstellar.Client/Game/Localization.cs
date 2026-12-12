using System;
using System.Collections.Generic;
using System.Reflection;
using System.Xml;

namespace Interstellar.Game;

public static class Localization
{
    private const string DefaultLocale = "en";

    private static Dictionary<string, string>? _strings;

    private static readonly Dictionary<int, string> LanguageMap = new()
    {
        [0] = "en",
        [13] = "zh-Hans",
        [14] = "zh-Hant",
    };

    public static void Load()
    {
        int language = (int)AmongUs.Data.DataManager.Settings.Language.CurrentLanguage;
        string locale = LanguageMap.TryGetValue(language, out var mapped) ? mapped : DefaultLocale;

        if (!LoadLocale(locale) && locale != DefaultLocale)
            LoadLocale(DefaultLocale);
    }

    private static bool LoadLocale(string locale)
    {
        string resource = $"Interstellar.Resources.Locales.{locale}.xml";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
        if (stream == null)
        {
            InterstellarPlugin.Logger?.LogWarning($"[VC] locale {locale} missing");
            return false;
        }

        try
        {
            var document = new XmlDocument();
            document.Load(stream);

            var data = new Dictionary<string, string>();
            var nodes = document.SelectNodes("//string[@name]");
            if (nodes == null) return false;

            foreach (XmlNode node in nodes)
            {
                string? name = node.Attributes?["name"]?.Value;
                if (!string.IsNullOrEmpty(name))
                    data[name] = node.InnerText;
            }

            _strings = data;
            return true;
        }
        catch (Exception ex)
        {
            InterstellarPlugin.Logger?.LogWarning($"[VC] locale {locale}: {ex.Message}");
            return false;
        }
    }

    public static string Get(string key)
    {
        string normalized = key.Trim();
        return _strings != null && _strings.TryGetValue(normalized, out var text)
            ? text
            : normalized;
    }
}
