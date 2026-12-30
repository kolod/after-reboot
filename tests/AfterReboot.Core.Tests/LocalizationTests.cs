using System.Text.RegularExpressions;
using AfterReboot.Core.Analysis;
using AfterReboot.Core.Dumps;
using AfterReboot.Core.Hardware;
using AfterReboot.Core.Localization;

namespace AfterReboot.Core.Tests;

public sealed partial class LocalizationTests
{
    [GeneratedRegex(@"\{(\d+)(:[^}]*)?\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"T\.(?:Get|F)\(""(?<key>[A-Za-z_]+)""|Key=(?<key>[A-Za-z_]+)|""(?<key>(?:Autostart|Dumps|Dump|Field|Sum|Adv)_[A-Za-z_]+)""")]
    private static partial Regex KeyUsage();

    [Fact]
    public void Both_languages_have_the_same_keys()
    {
        Assert.Empty(Strings.Uk.Keys.Except(Strings.En.Keys));
        Assert.Empty(Strings.En.Keys.Except(Strings.Uk.Keys));
    }

    [Fact]
    public void Both_languages_use_the_same_placeholders()
    {
        foreach (var (key, english) in Strings.En)
        {
            var expected = Placeholder().Matches(english).Select(m => m.Groups[1].Value).Order().ToList();
            var actual = Placeholder().Matches(Strings.Uk[key]).Select(m => m.Groups[1].Value).Order().ToList();
            Assert.True(expected.SequenceEqual(actual), $"Placeholders differ for {key}");
        }
    }

    [Fact]
    public void Every_enum_based_key_exists()
    {
        var keys = Enum.GetValues<RebootKind>().Select(k => "Kind_" + k)
            .Concat(Enum.GetValues<BootType>().Select(k => "BootType_" + k))
            .Concat(Enum.GetValues<BugCheckCategory>().Select(k => "Cat_" + k))
            .Concat(Enum.GetValues<BugCheckCategory>().Select(k => "Adv_Cat_" + k))
            .Concat(Enum.GetValues<DumpKind>().Select(k => "DumpKind_" + k))
            .Concat(Enum.GetValues<CoreType>().Select(k => "Core_" + k))
            .Concat(Enum.GetValues<CoreEvidenceKind>().Select(k => "CoreEvidence_" + k));

        Assert.Empty(keys.Except(Strings.En.Keys));
    }

    [Fact]
    public void Every_key_used_in_the_source_exists()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AfterReboot.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var missing = Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal))
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.EndsWith("Strings.cs", StringComparison.Ordinal))
            .SelectMany(f => KeyUsage().Matches(File.ReadAllText(f)).Select(m => m.Groups["key"].Value))
            .Where(k => !k.EndsWith('_') && !Strings.En.ContainsKey(k))
            .Distinct()
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Formatting_helpers_work_in_both_languages()
    {
        foreach (var language in new[] { "uk", "en" })
        {
            T.SetLanguage(language);
            Assert.Equal(language, T.Language);
            Assert.NotEmpty(T.Duration(TimeSpan.FromHours(30)));
            Assert.NotEmpty(T.Size(5L << 30));
            Assert.DoesNotContain("{", T.F("Hero_BootedAt", "a", "b"), StringComparison.Ordinal);
        }
    }
}
