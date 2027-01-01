using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    [Theory]
    [InlineData(GameKind.JA)]
    [InlineData(GameKind.MB2)]
    [InlineData(GameKind.SWGL)]
    public async Task ConfiguredRegistrationsCompareGameSpecificRulesWithoutRunningModules(GameKind game)
    {
        string code = WriteText(Path.Combine("source", "nested", "register.cpp"), """
            // trap_R_RegisterShader("gfx/comment");
            /* trap_R_RegisterShader("gfx/comment");
               "gfx/comment" */
            trap_R_RegisterShaderNoMip(
                "gfx/extra"); // "gfx/comment"
            trap_S_RegisterSound(va("sound/custom%i.wav", n), false);
            RegisterShader("gfx/%s");
            RegisterModel(dynamicName);
            RegisterEffect("effects/blaster/deflect.efx");
            RegisterEffect("effects/amban/ambanshock");
            RegisterEffect("effects/clone/flesh_impact");
            """);
        string module = WriteText(Path.Combine("external", "renamed.bin"), "gfx/extra_binary\0gfx/test%c\0gfx/%s\0");
        string other = WriteText(Path.Combine("external", "another.bin"), "gfx/swgl_only\0SWGL MP\0");
        string mb = WriteText(Path.Combine("external", "mod.bin"), "gfx/mb_only\0Movie Battles II\0");
        var settings = new ProfileSettings
        {
            Name = "Scan", Kind = game,
            AssetSourceDirectories = [Path.Combine(_dir, "source"), Path.GetDirectoryName(code)!],
            AssetModules = [module, other, mb]
        };
        string archive = Pack("sources.pk3", ("gfx/extra.png", []), ("gfx/comment.png", []), ("gfx/unknown.png", []),
            ("sound/custom12.wav", []), ("gfx/extra_binary.png", []), ("gfx/testA.png", []),
            ("gfx/swgl_only.png", []), ("gfx/mb_only.png", []));
        var profile = new GameProfile(settings);
        new FileService().LoadPk3(profile, archive);
        profile.RegisterLooseAsset(module);
        var browser = new AssetBrowserViewModel(profile);
        await browser.LoadAsync(Token);
        await browser.FindUnusedAsync(Token);
        var report = await browser.UsageReportAsync(Token);
        Assert.True(report.Complete);
        Assert.Single(report.Coverage, c => c.Source == code && c.Outcome == "Scanned");
        Assert.Contains(report.Registrations, r => r.Lookup == "gfx/extra" && r.Line == 5 && r.Source == code && r.Library == null);
        Assert.DoesNotContain(report.Registrations, r => r.Lookup.Contains("comment"));
        Assert.Contains(report.Registrations, r => r.Library == "OpenJK" && r.Lookup == "effects/blaster/deflect.efx");
        Assert.Equal(game == GameKind.MB2, report.Registrations.Any(r => r.Library == "MB2"));
        Assert.Equal(game == GameKind.SWGL, report.Registrations.Any(r => r.Library == "SWGL"));
        Assert.Contains(report.Registrations, r => r.Dynamic && r.Lookup == "RegisterModel");
        Assert.Contains(report.Registrations, r => r.Dynamic && r.Lookup == "gfx/%s" && r.Source == module);
        var files = report.Files.ToDictionary(f => f.Path);
        Assert.Contains(files["gfx/extra.png"].Evidence, line => line.Contains("line 5"));
        Assert.Contains(files["sound/custom12.wav"].Evidence, line => line.Contains("custom%i"));
        Assert.Contains(files["gfx/testA.png"].Evidence, line => line.Contains("renamed.bin"));
        Assert.True(files["gfx/comment.png"].Flagged);
        Assert.True(files["gfx/unknown.png"].Flagged);
        Assert.False(files["gfx/extra_binary.png"].Flagged);
        Assert.Equal(game != GameKind.MB2, files["gfx/mb_only.png"].Flagged);
        Assert.Equal(game != GameKind.SWGL, files["gfx/swgl_only.png"].Flagged);
        Assert.Contains(browser.RegistrationReview().Changes, c => c.Contains("Review dynamic"));
        Assert.Contains(CsvRows(Encoding.UTF8.GetBytes(report.Csv())), r => r["Kind"] == "registration" && r["Reason"].Contains("Line 5"));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(report.Json()));
        Assert.Equal(report.Registrations, AssetUsageReport.Read(stream).Registrations);
    }

    [Fact]
    public async Task ScanSettingsAreDetachedAndMissingRootsAreReportedUntilRetry()
    {
        Pack("base.pk3", ("gfx/retry.png", []));
        var settings = _profile.Settings;
        settings.Name = "Local";
        string root = Path.Combine(_dir, "later");
        string module = Path.Combine(_dir, "path", "later.dll");
        var editor = new ProfileDialogViewModel(settings) { SourceDirectories = "relative" };
        Assert.False(editor.IsValid);
        editor.SourceDirectories = root + "\n" + root;
        editor.Modules = module;
        Assert.True(editor.IsValid);
        var copy = editor.BuildSettings();
        Assert.Empty(settings.AssetModules);
        Assert.Empty(settings.AssetSourceDirectories);
        Assert.Equal([root], copy.AssetSourceDirectories);
        Assert.Equal([module], new ProfileDialogViewModel(copy).BuildSettings().AssetModules);
        _profile.UpdateSettings(copy);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        await browser.FindUnusedAsync(Token);
        Assert.Contains(browser.Coverage, c => c.Source == root && c.Outcome == ScanOutcome.Failed);
        Assert.Contains(browser.Coverage, c => c.Source == module && c.Outcome == ScanOutcome.Failed);
        Assert.False((await browser.UsageReportAsync(Token)).Complete);
        WriteText("later/code.h", "RegisterShader(\"gfx/retry\");");
        WriteText("path/later.dll", "");
        await browser.FindUnusedAsync(Token);
        Assert.True((await browser.UsageReportAsync(Token)).Complete);
        Assert.Empty(browser.Rows);
    }
}
