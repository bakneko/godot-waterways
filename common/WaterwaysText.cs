using System;
using System.Globalization;
using Godot;

namespace Bakneko.Waterways;

/// <summary>
/// Lightweight localization helper for plugin UI text: returns Chinese when the
/// active Godot locale starts with "zh", otherwise English.
/// </summary>
public static class WaterwaysText
{
    private static bool? _isChinese;

    public static bool IsChinese
    {
        get
        {
            _isChinese ??= DetectChinese();
            return _isChinese.Value;
        }
    }

    /// <summary>Returns the Chinese or English text for the current locale.</summary>
    public static string T(string zh, string en)
    {
        return IsChinese ? zh : en;
    }

    /// <summary>Selects the template for the current locale and formats it with invariant culture.</summary>
    public static string Format(string zh, string en, params object[] args)
    {
        return string.Format(CultureInfo.InvariantCulture, T(zh, en), args);
    }

    private static bool DetectChinese()
    {
        string locale = TranslationServer.GetLocale();
        if (string.IsNullOrEmpty(locale))
        {
            locale = OS.GetLocale();
        }

        return !string.IsNullOrEmpty(locale)
            && locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    }
}
