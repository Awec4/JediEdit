using System.Text.Json;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>EDIT-01: resized grid widths persist per file type and stable
/// column id, independently for each type.</summary>
public class GridColumnWidthPersistenceTests : TempFolderTests
{
    [Fact]
    public void Widths_AreStoredPerFileTypeAndColumn_AndSavedOnce()
    {
        int saves = 0;
        var settings = new AppSettings();
        var vm = TestApp.CreateViewModel(settings, [], settingsSaver: _ => { saves++; return true; });

        vm.SetGridColumnWidths([
            (".mbch", "origin", 260),
            (".mbtc", "origin", 150),
            (".mbch", "field:model", 240),
        ]);

        Assert.Equal(1, saves);
        Assert.Equal(260.0, vm.GridColumnWidth(".mbch", "origin"));
        Assert.Equal(150.0, vm.GridColumnWidth(".mbtc", "origin"));
        Assert.Equal(240.0, vm.GridColumnWidth(".mbch", "field:model"));
        Assert.Null(vm.GridColumnWidth(".mbch", "issues")); // never resized: measured width applies
        Assert.Null(vm.GridColumnWidth(".mbch", "unknown"));
    }

    [Fact]
    public void Widths_SurviveSettingsRoundTrip()
    {
        var settings = new AppSettings();
        var vm = TestApp.CreateViewModel(settings, []);
        vm.SetGridColumnWidths([(".mbch", "origin", 260), (".mbtc", "origin", 150)]);

        string json = JsonSerializer.Serialize(settings);
        var loaded = SettingsStore.LoadFromText(json);
        var reopened = TestApp.CreateViewModel(loaded, []);

        Assert.Equal(260.0, reopened.GridColumnWidth(".mbch", "origin"));
        Assert.Equal(150.0, reopened.GridColumnWidth(".mbtc", "origin"));
        Assert.Null(reopened.GridColumnWidth(".veh", "origin"));
    }

    [Fact]
    public void Widths_InvalidEntriesAreDropped()
    {
        var settings = new AppSettings
        {
            GridColumnWidths = new()
            {
                [".mbch"] = new() { ["origin"] = -5, ["issues"] = 120 },
                [".mbtc"] = new() { ["origin"] = double.NaN }
            }
        };
        var vm = TestApp.CreateViewModel(settings, []);

        Assert.Null(vm.GridColumnWidth(".mbch", "origin"));
        Assert.Equal(120.0, vm.GridColumnWidth(".mbch", "issues"));
        Assert.Null(vm.GridColumnWidth(".mbtc", "origin"));

        vm.SetGridColumnWidths([(".mbch", "type", 0), ("", "type", 90), (".veh", "", 90)]);
        Assert.Null(vm.GridColumnWidth(".mbch", "type"));
        Assert.Null(vm.GridColumnWidth(".veh", "type"));
    }

    [Fact]
    public void Widths_SurviveTheSettingsDialog()
    {
        var settings = new AppSettings();
        var vm = TestApp.CreateViewModel(settings, []);
        vm.SetGridColumnWidths([(".mbch", "origin", 260)]);

        var dialog = new SettingsDialogViewModel(vm.Settings, [], null);
        var built = dialog.BuildSettings();

        Assert.Equal(260.0, built.GridColumnWidths[".mbch"]["origin"]);
    }
}
