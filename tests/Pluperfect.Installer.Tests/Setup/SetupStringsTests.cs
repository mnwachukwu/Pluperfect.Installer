using Pluperfect.Installer.Setup.Localization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Pluperfect.Installer.Tests.Setup;

[TestFixture]
public partial class SetupStringsTests
{
    private static IEnumerable<string> Translations => SetupStrings.Languages.Select(l => l.Code).Where(c => c != "en");

    [TearDown]
    public void TearDown() => SetupStrings.Use("en");

    [Test]
    public void EveryConstant_HasAnEnglishString_AndEveryStringHasAConstant()
    {
        var constants = typeof(SetupStrings).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

        Assert.That(SetupStrings.Load("en").Keys, Is.EqualTo(constants));
    }

    [TestCaseSource(nameof(Translations))]
    public void ATranslation_HasTheSameKeys_InTheSameOrder(string code) =>
        Assert.That(SetupStrings.Load(code).Keys, Is.EqualTo(SetupStrings.Load("en").Keys));

    [TestCaseSource(nameof(Translations))]
    public void ATranslation_KeepsEveryPlaceholder(string code)
    {
        var english = SetupStrings.Load("en");
        var translated = SetupStrings.Load(code);

        Assert.Multiple(() =>
        {
            foreach (var (key, text) in english)
            {
                Assert.That(Placeholders(translated[key]), Is.EquivalentTo(Placeholders(text)), key);
            }
        });
    }

    [Test]
    public void ALanguageTheInstallerDoesNotHave_FallsBackToEnglish()
    {
        SetupStrings.Use("de");

        Assert.That(SetupStrings.Current, Is.EqualTo("en"));
    }

    [Test]
    public void AStringNamingTheApp_SaysItsName()
    {
        SetupStrings.Use("pt");

        Assert.That(SetupStrings.Format(SetupStrings.Window_Title, ("App", "Sample")), Is.EqualTo("Instalação de Sample"));
    }

    private static string[] Placeholders(string text) => [.. Placeholder().Matches(text).Select(m => m.Value)];

    [GeneratedRegex(@"\{\w+\}")]
    private static partial Regex Placeholder();
}
