using System.Globalization;
using System.Text.Json;

namespace CodeLooper.Localization;

/// <param name="Code">Two-letter code, also the name of the text file (Lang/&lt;code&gt;.json).</param>
/// <param name="Name">The language's own name, as shown in the language list.</param>
/// <param name="Culture">Culture for numbers and dates.</param>
public sealed record LanguageInfo(string Code, string Name, string Culture)
{
    public override string ToString() => Name;
}

/// <summary>
/// Interface texts in the chosen language. English is the default and the fallback for any text a translation
/// lacks. Texts live in embedded JSON files (key → text); <see cref="F"/> fills <c>{0}</c>-style placeholders
/// with the language's number format.
/// </summary>
public static class L
{
    public static readonly IReadOnlyList<LanguageInfo> Languages = new LanguageInfo[]
    {
        new("en", "English", "en-US"),
        new("ru", "Русский", "ru-RU"),
        new("uk", "Українська", "uk-UA"),
        new("pl", "Polski", "pl-PL"),
        new("de", "Deutsch", "de-DE"),
        new("fr", "Français", "fr-FR"),
        new("es", "Español", "es-ES"),
        new("pt", "Português", "pt-BR"),
        new("it", "Italiano", "it-IT"),
        new("ja", "日本語", "ja-JP"),
        new("zh", "中文", "zh-CN"),
    };

    public const string DefaultLanguage = "en";

    private static readonly Dictionary<string, string> Fallback = Load(DefaultLanguage) ?? new();
    private static Dictionary<string, string> _texts = Fallback;

    public static string Language { get; private set; } = DefaultLanguage;
    public static LanguageInfo Current => Languages.First(l => l.Code == Language);
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Raised after the language changed (on the caller's thread).</summary>
    public static event Action? Changed;

    public static void SetLanguage(string? code)
    {
        var info = Languages.FirstOrDefault(l => l.Code == code) ?? Languages[0];
        if (info.Code == Language && _texts.Count > 0) return;
        _texts = info.Code == DefaultLanguage ? Fallback : Load(info.Code) ?? Fallback;
        Language = info.Code;
        Culture = CultureInfo.GetCultureInfo(info.Culture);
        Changed?.Invoke();
    }

    /// <summary>The text for <paramref name="key"/> (English if the language lacks it, the key itself if none has it).</summary>
    public static string T(string key) =>
        _texts.TryGetValue(key, out var s) ? s : Fallback.TryGetValue(key, out s) ? s : key;

    /// <summary>The text for <paramref name="key"/> with its placeholders filled in.</summary>
    public static string F(string key, params object?[] args)
    {
        try { return string.Format(Culture, T(key), args); }
        catch (FormatException)
        {
            return Fallback.TryGetValue(key, out var en) ? string.Format(Culture, en, args) : key;
        }
    }

    /// <summary>
    /// A count with its word in the right plural form: the text of <c>key.one</c>, <c>key.few</c>,
    /// <c>key.many</c> or <c>key.other</c> (whichever the language uses for <paramref name="n"/>), with
    /// <c>{0}</c> the number.
    /// </summary>
    public static string P(string key, long n)
    {
        if (_texts.TryGetValue($"{key}.{PluralForm(Language, n)}", out var s))
            return string.Format(Culture, s, n);
        return Fallback.TryGetValue($"{key}.{PluralForm(DefaultLanguage, n)}", out s)
            ? string.Format(Culture, s, n)
            : n.ToString(Culture);
    }

    /// <summary>
    /// The English text with its placeholders filled in, whatever the chosen language: for the diagnostic
    /// journal, which stays readable to whoever looks into a problem.
    /// </summary>
    public static string E(string key, params object?[] args)
    {
        string text = Fallback.TryGetValue(key, out var s) ? s : key;
        try { return string.Format(CultureInfo.InvariantCulture, text, args); }
        catch (FormatException) { return text; }
    }

    /// <summary>The plural forms a language uses (the suffixes of its counted keys).</summary>
    public static IReadOnlyList<string> PluralForms(string language) => language switch
    {
        "ru" or "uk" or "pl" => ["one", "few", "many"],
        "ja" or "zh" => ["other"],
        _ => ["one", "other"],
    };

    /// <summary>CLDR plural category of an integer.</summary>
    public static string PluralForm(string language, long n)
    {
        long m10 = Math.Abs(n) % 10, m100 = Math.Abs(n) % 100;
        switch (language)
        {
            case "ru":
            case "uk":
                if (m10 == 1 && m100 != 11) return "one";
                if (m10 is >= 2 and <= 4 && m100 is < 12 or > 14) return "few";
                return "many";
            case "pl":
                if (n == 1) return "one";
                if (m10 is >= 2 and <= 4 && m100 is < 12 or > 14) return "few";
                return "many";
            case "fr":
                return n is 0 or 1 ? "one" : "other";
            case "ja":
            case "zh":
                return "other";
            default:
                return n == 1 ? "one" : "other";
        }
    }

    /// <summary>All texts of a language as stored (for tests).</summary>
    public static IReadOnlyDictionary<string, string>? Texts(string code) => Load(code);

    private static Dictionary<string, string>? Load(string code)
    {
        var asm = typeof(L).Assembly;
        string? name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith($".Lang.{code}.json", StringComparison.Ordinal));
        if (name is null) return null;
        using var stream = asm.GetManifestResourceStream(name);
        if (stream is null) return null;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
    }
}
