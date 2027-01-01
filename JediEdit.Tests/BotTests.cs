using System.Linq;
using System.Text;
using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public sealed class BotTests : TempFolderTests
{
    [Fact]
    public async Task PersonalityLinkReturnsToTheSameDeclarationAndReopens()
    {
        const string text = "{\nname first\npersonality missing.jkb\n}\n{\nname second\npersonality /botfiles/ace.jkb\n}\n";
        const string path = "botfiles/ace.jkb";
        const string source = "GeneralBotInfo\n{\nreflex 200 // keep\n}\n";
        string edited = source.Replace("200", "150");
        foreach (bool reopen in new[] { false, true })
        {
            var vm = TestApp.CreateViewModel();
            var profile = vm.Open();
            var bot = new GameFile(Encoding.UTF8.GetBytes(text), "scripts/ace.bot", "bots.pk3", null, 0);
            profile.AddFile(bot);
            var shadow = new GameFile(Encoding.UTF8.GetBytes(source), path, "a.pk3", null, 0);
            var winner = new GameFile(Encoding.UTF8.GetBytes(reopen ? edited : source), path, "z.pk3", null, 0);
            profile.AddFile(shadow);
            profile.AddFile(winner);
            vm.RebuildRows();
            var bots = vm.Rows.Where(r => r.Entry.File == bot).OrderBy(r => r.Entry.BlockIndex).ToArray();
            await vm.TrySelectRowAsync(bots[0]);
            Assert.Empty(vm.Form!.Sections.SelectMany(s => s.RelatedFiles));
            await vm.TrySelectRowAsync(bots[1]);
            var link = Assert.Single(vm.Form!.Sections.SelectMany(s => s.RelatedFiles));
            Assert.Same(winner, link.File);
            await link.OpenAsync();
            Assert.Same(winner, vm.SelectedRow!.Entry.File);
            if (!reopen)
            {
                vm.Form!.Field("reflex").Value = "150";
                vm.Form!.Commit();
            }
            Assert.Equal(edited, vm.Editor.Text);
            await Assert.Single(vm.Form!.Sections.SelectMany(s => s.RelatedFiles)).OpenAsync();
            Assert.Same(bots[1], vm.SelectedRow);
            Assert.Equal(source, shadow.CurrentText);
            Assert.Equal(text, bot.CurrentText);
            edited = winner.CurrentText;
        }
    }

    [Theory]
    [InlineData(true, "scripts/test.bot")]
    [InlineData(false, "scripts/test.bot")]
    [InlineData(true, "botfiles/bots.txt")]
    [InlineData(false, "botfiles/bots.txt")]
    public async Task BotDiagnosticsAndEditFollowTheSelectedDeclaration(bool archive, string path)
    {
        const string source = "{\r\nname \"^1Ace\"\r\nmodel hero/red\r\nsaber1 blade\r\nsaber2 none\r\npersonality /botfiles/ace.jkb\r\n}\n" +
            "{\nname \"^1Ace\"\nmodel hero\npersonality missing.jkb\nunknown abc // keep\n}\n";
        string loose = Path.Combine(_dir, path);
        Directory.CreateDirectory(Path.GetDirectoryName(loose)!);
        Directory.CreateDirectory(Path.Combine(_dir, "botfiles"));
        File.WriteAllText(loose, source);
        string personality = Path.Combine(_dir, "botfiles/ace.jkb");
        File.WriteAllText(personality, "GeneralBotInfo\n{\n}\n");
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(archive ? [] : [loose, personality]);
        if (archive)
        {
            string pk3 = Path.Combine(_dir, "bots.pk3");
            using (var zip = System.IO.Compression.ZipFile.Open(pk3, System.IO.Compression.ZipArchiveMode.Create))
            {
                System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, loose, path);
                System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, personality, "botfiles/ace.jkb");
            }
            new Services.FileService().LoadPk3(profile, pk3);
        }
        profile.Assets.Add(AssetKind.PlayerModel, "hero");
        profile.Assets.Add(AssetKind.Saber, "blade");
        vm.RebuildRows();
        var rows = vm.Rows.Where(r => r.FileTypeId == ".bot").OrderBy(r => r.Entry.BlockIndex).ToArray();
        Assert.Equal(2, rows.Length);
        await vm.TrySelectRowAsync(rows[0]);
        Assert.Contains(vm.DiagnosticIssues, d => d.Code == "bot-duplicate");
        Assert.DoesNotContain(vm.DiagnosticIssues, d => d.Code == "bot-missing");
        Assert.Null(profile.BotPersonality("/wrong/ace.jkb"));
        await vm.TrySelectRowAsync(rows[1]);
        Assert.Contains(vm.DiagnosticIssues, d => d.Code == "bot-missing" && d.Key == "personality");
        Assert.Equal(source, vm.Editor.Text);
        vm.Form!.Field("name").Value = "^2New";
        vm.Form!.Commit();
        Assert.Equal(source.Replace("^1Ace\"\nmodel hero\n", "^2New\"\nmodel hero\n"), vm.Editor.Text);
    }

    [Theory]
    [InlineData("scripts/team.bot")]
    [InlineData("botfiles/bots.txt")]
    public async System.Threading.Tasks.Task BrowseAnonymousBotsWithoutChanges(string path)
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings());
        vm.SetActiveProfile(profile);
        const string source = "{\nname ^1hero\nunknown a // keep\n}\n{\nname ^1hero\npersonality /missing.jkb\n}";
        var file = new GameFile(Encoding.UTF8.GetBytes(source), path, "test.pk3", null, 0);
        profile.AddFile(file);
        vm.RebuildRows();
        Assert.Equal(2, vm.Rows.Count);
        await vm.TrySelectRowAsync(vm.Rows.Last());
        Assert.NotNull(vm.Form);
        Assert.Equal(source, file.CurrentText);
        Assert.False(KnownFormats.HasForm("other/bots.txt"));
        Assert.False(profile.BotField("personality", "/missing.jkb"));
    }
}
