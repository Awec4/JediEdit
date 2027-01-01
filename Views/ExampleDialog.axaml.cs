using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Views;

public sealed partial class ExampleDialog : Window
{
    private IssueExample? _example;
    private readonly string _extension = "";

    public ExampleDialog() => InitializeComponent();

    internal ExampleDialog(GameFile file, DiagnosticIssue issue, TemplateService templates, GameKind kind) : this()
    {
        _extension = file.Extension;
        Expected.Text = $"Reducing {issue.Code}…";
        Opened += async (_, _) =>
        {
            try
            {
                var template = templates.FindForFile(file.EntryPath, kind) ?? throw new InvalidOperationException("No format template.");
                _example = await Task.Run(() => new IssueExample(file, issue, template, templates.Enums.ForGame(kind)));
                Expected.Text = _example.Summary;
                Sample.Text = _example.Text;
                Export.IsEnabled = true;
            }
            catch (Exception ex) { Expected.Text = ex.Message; }
        };
    }

    private void OnClose(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();

    private async void OnExport(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_example == null) return;
        try
        {
            var destination = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export to a new file", SuggestedFileName = "example" + _extension
            });
            if (destination?.TryGetLocalPath() is not { } path) return;
            _example.Export(path);
            Notice.Text = "Exported to " + path;
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
}
