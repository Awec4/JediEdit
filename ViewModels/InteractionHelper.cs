using Avalonia.Controls;
using Avalonia.Platform.Storage;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace JediEdit.ViewModels
{
    public static class InteractionHelper
    {
        public static Func<TopLevel?>? GetTopLevelProvider { get; set; }

        private static readonly IReadOnlyList<FilePickerFileType> ZipFileTypeFilter = new List<FilePickerFileType>
        {
            new FilePickerFileType(".pk3")
            {
                Patterns = new[] { "*.pk3" },
                MimeTypes = new[] { "application/zip" }
            }
        };

        private static readonly IReadOnlyList<FilePickerFileType> TextFileTypeFilter = new List<FilePickerFileType>
        {
            new FilePickerFileType("Jedi Academy Text")
            {
                Patterns = new[] { "*.sab", "*.npc", "*.veh", "*.vwp" },
                MimeTypes = new[] { "text/plain" }
            },
            new FilePickerFileType("Movie Battles 2 Text")
            {
                Patterns = new[] { "*.sab", "*.npc", "*.veh", "*.vwp", "*.mbch", "*.mbtc" },
                MimeTypes = new[] { "text/plain" }
            },
            new FilePickerFileType("SWGL Text")
            {
                Patterns = new[] { "*.sab", "*.npc", "*.veh", "*.vwp", "*.wpn", "*.itm" },
                MimeTypes = new[] { "text/plain" }
            },
        };

        public static async Task<List<string>?> OpenZipFileAsync()
        {
            var topLevel = GetTopLevelProvider?.Invoke();
            if (topLevel?.StorageProvider == null)
                return null;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open PK3 File",
                AllowMultiple = true,
                FileTypeFilter = ZipFileTypeFilter,
            });

            var result = new List<string>();
            foreach (var file in files)
            {
                result.Add(file.Path.LocalPath);
            }
            return result;
        }

        public static async Task<string?> OpenTextFileAsync()
        {
            var topLevel = GetTopLevelProvider?.Invoke();
            if (topLevel?.StorageProvider == null)
                return null;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open Text File",
                AllowMultiple = false,
                FileTypeFilter = TextFileTypeFilter,
            });

            return files.Count > 0 ? files[0].Path.LocalPath : null;
        }
    }
}