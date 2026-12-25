using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OpenQCY_Desktop.Protocol;
using OpenQCY_Desktop.Services;

namespace OpenQCY.Desktop.Tests;

[TestClass]
public sealed partial class UiTextTests
{
    [TestMethod]
    [DataRow("pt-BR", true)]
    [DataRow("pt-PT", true)]
    [DataRow("en-US", false)]
    [DataRow("de-DE", false)]
    [DataRow("", false)]
    public void PortugueseIsUsedOnlyForPortugueseWindows(string culture, bool portuguese)
    {
        Assert.AreEqual(portuguese, UiText.ForCulture(CultureInfo.GetCultureInfo(culture)) is not null);
    }

    [TestMethod]
    public void TranslationFollowsTheDetectedLanguage()
    {
        // Exercises the real lookup, so it needs the language chosen before UiText is first used.
        Assert.AreEqual("Som", UiText.T("Sound"));
        Assert.AreEqual("Aplicando Som…", UiText.F("Applying {0}…", UiText.T("Sound")));
        Assert.AreEqual("not a key", UiText.T("not a key"));
    }

    [ModuleInitializer]
    internal static void UsePortuguese() =>
        Environment.SetEnvironmentVariable(UiText.LanguageVariable, "pt-BR");

    [TestMethod]
    public void EveryInterfaceStringHasAPortugueseTranslation()
    {
        var viewModel = Read("ViewModels", "MainPageViewModel.cs") +
            Read("ViewModels", "EqualizerBandViewModel.cs");
        var gestures = Read("ViewModels", "GestureViewModel.cs");
        var keys = CodeKey().Matches(viewModel).Select(match => match.Groups[1].Value)
            .Concat(OptionKey().Matches(viewModel).Select(match => match.Groups[1].Value))
            .Concat(new[] { Read("MainPage.xaml"), Read("Views", "TrayFlyout.xaml") }
                .SelectMany(xaml => XamlKey().Matches(xaml))
                .Select(match => match.Groups[1].Value.Replace("\\'", "'")))
            .Concat(QcyDeviceModel.All.SelectMany(model => model.EqualizerPresets.Keys.Concat(model.CancellationModes.Keys)))
            .Concat(GestureAction().Matches(gestures).Select(match => match.Groups[1].Value))
            .Concat(GestureTitle().Matches(viewModel).Select(match => match.Groups[1].Value)
                .SelectMany(title => new[] { title, $"{title} · left", $"{title} · right" }))
            .Concat(FilterNames().Match(viewModel).Groups[1].Value.Split(',').Select(name => name.Trim(' ', '"')))
            .Append("Unknown")
            .Distinct()
            .ToArray();

        Assert.IsGreaterThan(150, keys.Length);
        var missing = keys.Where(key => !UiText.Portuguese.ContainsKey(key)).ToArray();
        Assert.IsEmpty(missing, string.Join(Environment.NewLine, missing));
    }

    [TestMethod]
    public void TranslationsKeepTheirPlaceholders()
    {
        foreach (var (key, value) in UiText.Portuguese)
        {
            CollectionAssert.AreEquivalent(
                Placeholder().Matches(key).Select(match => match.Value).ToArray(),
                Placeholder().Matches(value).Select(match => match.Value).ToArray(),
                key);
        }
    }

    private static string Read(params string[] path) =>
        File.ReadAllText(Path.Combine([Root(), .. path]));

    private static string Root([CallerFilePath] string file = "") =>
        Path.GetDirectoryName(Path.GetDirectoryName(file))!;

    [GeneratedRegex("UiText\\.[TF]\\(\\s*\"([^\"]+)\"")]
    private static partial Regex CodeKey();

    // Selectable values: ["Name"] = id, and defaults or list items such as "5 minutes" => 5.
    [GeneratedRegex("(?:\\[\"([^\"]+)\"\\] = )")]
    private static partial Regex OptionKey();

    [GeneratedRegex("\\(\"([^\"]+)\", 0x")]
    private static partial Regex GestureAction();

    [GeneratedRegex("new\\(\"([^\"]+)\", (?:true|false), 0x")]
    private static partial Regex GestureTitle();

    [GeneratedRegex("FilterTypeNames =\\s*\\[([^\\]]+)\\]")]
    private static partial Regex FilterNames();

    [GeneratedRegex("services:Tr Key='((?:[^'\\\\]|\\\\.)+)'")]
    private static partial Regex XamlKey();

    [GeneratedRegex("\\{\\d[^}]*\\}")]
    private static partial Regex Placeholder();
}
