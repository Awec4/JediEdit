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
        var model = Add("a/modeldata.cfg", source);
        var form = vm.BuildForm(model)!;
        form.Field("hitPersonShotEffect").Value = "new.efx";
        form.Commit();
        Assert.Equal(source.Replace("old.", "new."), model.CurrentText);
    }
}
