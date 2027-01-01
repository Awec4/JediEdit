using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class ModelDataTests : TempFolderTests
{
    [Fact]
    public void PatternsAreRankedWithinProfile()
    {
        foreach (var (format, pattern) in new[] { ("short", "a*.cfg"), ("long", "*_def.cfg"),
                     ("exact", "a_def.cfg"), ("bad", "a*b.cfg"), ("double", "**.cfg") })
            File.WriteAllText(Path.Combine(_dir, format + ".json"),
                $$"""{"Format":"{{format}}","Extensions":[".cfg"],"FileNames":["{{pattern}}"],"Games":["mb2"]}""");
        var service = new TemplateService(_dir, TestApp.Enums());
        Assert.Equal(2, service.LoadProblems.Count);
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal("exact", service.FindForFile("a_def.cfg", GameKind.MB2)?.Format);
            Assert.Equal("long", service.FindForFile("dir/AB_DEF.CFG", GameKind.MB2)?.Format);
            Assert.Equal("short", service.FindForFile("abc.cfg", GameKind.MB2)?.Format);
            Assert.Null(service.FindForFile("abc.cfg", GameKind.JA));
            Assert.Null(service.FindForFile("other.cfg", GameKind.MB2));
            ((List<FormatTemplate>)service.Templates).Reverse();
        }
    }

    [Theory]
    [InlineData("z", "a*.cfg", "a", "b*.cfg", "ab.cfg", "z")]
    [InlineData("z", "ab*.cfg", "a", "*ab.cfg", "abab.cfg", "a")]
    [InlineData("z", "A*.cfg", "a", "a*.cfg", "ab.cfg", "a")]
    public void EqualLengthPatternsIgnoreDiscoveryOrder(string first, string firstPattern, string second,
        string secondPattern, string file, string expected)
    {
        foreach (var (format, pattern) in new[] { (first, firstPattern), (second, secondPattern) })
            File.WriteAllText(Path.Combine(_dir, format + ".json"),
                $$"""{"Format":"{{format}}","Extensions":[".cfg"],"FileNames":["{{pattern}}"],"Games":["mb2"]}""");
        var service = new TemplateService(_dir, TestApp.Enums());
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(expected, service.FindForFile(file, GameKind.MB2)?.Format);
            ((List<FormatTemplate>)service.Templates).Reverse();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExactNameWinsRegardlessOfDiscoveryOrder(bool exactFirst)
    {
        File.WriteAllText(Path.Combine(_dir, "a.json"), """{"Format":"cfg","Extensions":[".cfg"]}""");
        File.WriteAllText(Path.Combine(_dir, "b.json"), """{"Format":"special","Extensions":[".cfg"],"FileNames":["modeldata.cfg"],"Games":["mb2"]}""");
        var templates = new TemplateService(_dir, TestApp.Enums());
        if (exactFirst != (templates.Templates.First().Format == "special"))
            ((List<FormatTemplate>)templates.Templates).Reverse();
        Assert.Equal("special", templates.FindForFile("a/MODELDATA.CFG", GameKind.MB2)?.Format);
        Assert.Equal("cfg", templates.FindForFile("modeldata.cfg", GameKind.JA)?.Format);
        Assert.Equal("cfg", templates.FindForFile("other.cfg", GameKind.MB2)?.Format);
    }

    [Fact]
    public async System.Threading.Tasks.Task OtherProfileHasNoModelDataDiagnosticsOrScanTemplate()
    {
        var vm = TestApp.CreateViewModel();
        string path = Path.Combine(_dir, "modeldata.cfg");
        File.WriteAllText(path, "breathes \"9\"\n");
        var profile = vm.Open(path);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.Empty(vm.DiagnosticIssues);
        Assert.Null(vm.Form);
        Assert.False(ReferenceIndex.IsScannable(profile.Files.Single(),
            vm.Templates.FindForGame(path, profile.Kind.TemplateId())));
    }

    [Fact]
    public void OnlyVerifiedProfileAndShapeGetAForm()
    {
        const string source = "breathes \"0\"\r\nsounds_default\r\nunknown\r\nhitPersonShotEffect\t\"old.efx\" // shot\r\n";
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Kind = GameKind.MB2 });
        vm.SetActiveProfile(profile);
        GameFile Add(string path, string text)
        {
            var file = new GameFile(Encoding.UTF8.GetBytes(text), path, "a.pk3", null, 0);
            profile.AddFile(file);
            return file;
        }
        Assert.Null(vm.BuildForm(Add("other.cfg", source)));
        Assert.Null(vm.BuildForm(Add("bad/modeldata.cfg", "breathes unknown")));
        Assert.Null(vm.BuildForm(Add("bare/modeldata.cfg", "breathes 0")));
        Assert.Null(vm.BuildForm(Add("range/modeldata.cfg", "breathes \"2\"")));
        Assert.Null(vm.BuildForm(Add("missing/modeldata.cfg", "breathes \"1")));
        var model = Add("a/modeldata.cfg", source);
        var form = vm.BuildForm(model)!;
        form.Field("hitPersonShotEffect").Value = "new.efx";
        form.Commit();
        Assert.Equal(source.Replace("old.", "new."), model.CurrentText);
    }

    [Fact]
    public void NamedFormatRequiresProfileAndPreservesUnmodeledKeys()
    {
        var templates = TestApp.Templates();
        Assert.Null(templates.FindForFile("modeldata.cfg"));
        Assert.Null(templates.FindForFile("modeldata.cfg", GameKind.JA));
        Assert.Null(templates.FindForFile("modeldata.cfg", GameKind.SWGL));
        var template = templates.FindForFile("modeldata.cfg", GameKind.MB2)!;
        var document = JediEdit.Models.Fa.FaParser.Parse("breathes \"1\"\ndismemberEffect \"x\"\ndismemberEffect \"y\"\nbreathess \"y\"\n");
        Assert.True(template.MatchesShape(document));
        Assert.DoesNotContain(FileDiagnosticsService.Scan(document, template, templates.Enums),
            i => i.Code is DiagnosticCodes.UnknownKey or DiagnosticCodes.DuplicateKey);
    }
}
