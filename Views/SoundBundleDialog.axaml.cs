using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.Services.Audio;

namespace JediEdit.Views;

/// <summary>Reviews the files of a sound export. Returns true to choose a destination.</summary>
public sealed partial class SoundBundleDialog : Window
{
    public SoundBundleDialog() => InitializeComponent();

    internal SoundBundleDialog(SoundBundle bundle) : this()
    {
        Summary.Text = $"{bundle.Items.Count:N0} {(bundle.Items.Count == 1 ? "file" : "files")} · {bundle.TotalBytes:N0} bytes. " +
            "A text file beside the new PK3 lists the source of each file.";
        Members.ItemsSource = bundle.Items;
        Notes.Text = string.Join(Environment.NewLine, bundle.Notes);
        NotesTitle.IsVisible = Notes.IsVisible = bundle.Notes.Count > 0;
        Opened += (_, _) => Export.Focus();
    }

    private void OnExport(object? sender, RoutedEventArgs e) => Close(true);
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
