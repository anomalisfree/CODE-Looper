using System.Globalization;
using System.Text.RegularExpressions;
using CodeLooper.Localization;

namespace CodeLooper.Tests;

/// <summary>
/// Every translation has exactly the English keys (plurals in the forms its language uses), the same
/// placeholders, and formats without errors; every key the code and XAML use exists. Reads only the
/// embedded texts and the source files: the chosen language of the running app is never changed.
/// </summary>
public class LanguageFilesTests
{
    private static readonly IReadOnlyDictionary<string, string> En = L.Texts(L.DefaultLanguage)!;
    private static readonly Regex Placeholder = new(@"\{(\d+)(:[^}]*)?\}", RegexOptions.Compiled);

    private static HashSet<string> PluralBases() =>
        En.Keys.Where(k => k.EndsWith(".one") || k.EndsWith(".other"))
               .Select(k => k[..k.LastIndexOf('.')]).ToHashSet();

    public static TheoryData<string> Codes()
    {
        var data = new TheoryData<string>();
        foreach (var l in L.Languages) data.Add(l.Code);
        return data;
    }

    [Theory, MemberData(nameof(Codes))]
    public void Language_has_exactly_the_english_keys(string code)
    {
        var texts = L.Texts(code);
        Assert.NotNull(texts);
        var bases = PluralBases();
        var expected = En.Keys.Where(k => !bases.Contains(k[..Math.Max(0, k.LastIndexOf('.'))]))
            .Concat(bases.SelectMany(b => L.PluralForms(code).Select(f => $"{b}.{f}")))
            .ToHashSet();

        Assert.Empty(expected.Except(texts!.Keys).Order());
        Assert.Empty(texts.Keys.Except(expected).Order());
        Assert.All(texts, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), kv.Key));
    }

    [Theory, MemberData(nameof(Codes))]
    public void Placeholders_match_english_and_format(string code)
    {
        var texts = L.Texts(code)!;
        var bases = PluralBases();
        var culture = CultureInfo.GetCultureInfo(L.Languages.First(l => l.Code == code).Culture);
        object[] args = Enumerable.Repeat<object>(1.25, 10).ToArray();

        foreach (var (key, text) in texts)
        {
            int dot = key.LastIndexOf('.');
            if (dot > 0 && bases.Contains(key[..dot]))
            {
                Assert.All(Placeholder.Matches(text), m => Assert.Equal("{0}", m.Value));
                _ = string.Format(culture, text, 5L);
                continue;
            }
            string en = En[key];
            Assert.True(Tokens(en).SequenceEqual(Tokens(text)), $"{code}:{key} placeholders differ from English");
            Assert.True(en.StartsWith(' ') == text.StartsWith(' '), $"{code}:{key} leading space differs");
            Assert.True(en.Count(c => c == '|') == text.Count(c => c == '|'), $"{code}:{key} '|' count differs");
            var ex = Record.Exception(() => string.Format(culture, text, args));
            Assert.True(ex is null, $"{code}:{key} does not format: {ex?.Message}");
        }

        static IEnumerable<string> Tokens(string s) => Placeholder.Matches(s).Select(m => m.Value).Order();
    }

    [Theory, MemberData(nameof(Codes))]
    public void Plural_forms_are_ones_the_language_has(string code)
    {
        var forms = L.PluralForms(code);
        for (long n = 0; n <= 250; n++) Assert.Contains(L.PluralForm(code, n), forms);
    }

    [Fact]
    public void Russian_and_polish_plurals_pick_the_right_form()
    {
        Assert.Equal(["one", "few", "many", "many", "one", "few", "many"],
            new long[] { 1, 2, 5, 11, 21, 22, 25 }.Select(n => L.PluralForm("ru", n)));
        Assert.Equal(["one", "few", "many", "many", "many", "few", "many"],
            new long[] { 1, 2, 5, 11, 21, 22, 25 }.Select(n => L.PluralForm("pl", n)));
        Assert.Equal("one", L.PluralForm("fr", 0));
        Assert.Equal("other", L.PluralForm("en", 0));
    }

    [Fact]
    public void Every_language_file_is_listed_and_english_is_default()
    {
        Assert.Equal("en", L.DefaultLanguage);
        Assert.Equal("en", L.Languages[0].Code);
        var embedded = typeof(L).Assembly.GetManifestResourceNames()
            .Where(n => n.Contains(".Lang.") && n.EndsWith(".json"))
            .Select(n => n.Split('.')[^2]).Order();
        Assert.Equal(L.Languages.Select(l => l.Code).Order(), embedded);
    }

    [Fact]
    public void Every_key_used_in_code_and_xaml_exists()
    {
        string src = FindSourceRoot();
        var bases = PluralBases();
        var prefixes = En.Keys.Select(k => k.Split('.')[0]).ToHashSet();
        string[] fileEndings = [".json", ".log", ".wav", ".syx", ".codepreset", ".codebank", ".png", ".txt", ".exe", ".dll"];
        var literal = new Regex(@"""([a-z]+\.[A-Za-z0-9.]+)""");
        var markup = new Regex(@"\{l:T ([^}\s]+)\}");
        var missing = new List<string>();

        foreach (var file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            if (file.EndsWith(".cs"))
            {
                foreach (Match m in literal.Matches(File.ReadAllText(file)))
                {
                    string k = m.Groups[1].Value;
                    if (!prefixes.Contains(k.Split('.')[0]) || fileEndings.Any(k.EndsWith)) continue;
                    if (!En.ContainsKey(k) && !bases.Contains(k)) missing.Add($"{Path.GetFileName(file)}: {k}");
                }
            }
            else if (file.EndsWith(".xaml"))
            {
                foreach (Match m in markup.Matches(File.ReadAllText(file)))
                    if (!En.ContainsKey(m.Groups[1].Value)) missing.Add($"{Path.GetFileName(file)}: {m.Groups[1].Value}");
            }
        }
        Assert.Empty(missing);
    }

    private static string FindSourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string src = Path.Combine(dir.FullName, "src");
            if (File.Exists(Path.Combine(src, "CodeLooper.Core", "Lang", "en.json"))) return src;
        }
        throw new DirectoryNotFoundException("Source folder with CodeLooper.Core/Lang/en.json not found above " + AppContext.BaseDirectory);
    }
}
