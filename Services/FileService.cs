using JediEdit.Models;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;

namespace JediEdit.Services
{
    public class FileService : IFileService
    {
        public IEnumerable<Mbch> OpenZipFile(string filePath)
        {
            var mbchs = new List<Mbch>();
            using var archive = ZipFile.Open(filePath, ZipArchiveMode.Read);
            
            foreach (var entry in archive.Entries)
            {
                if (entry == null || entry.FullName.EndsWith('/'))
                    continue;

                var entryFileName = entry.FullName.Split('.');
                if (entryFileName.Length < 2)
                    continue;

                var extension = entryFileName.Last().ToLowerInvariant();
                if (extension == "mbch")
                {
                    mbchs.Add(new Mbch(filePath, entry));
                }
            }

            return mbchs;
        }

        public async Task<string> OpenTextFileAsync(string filePath)
        {
            using var reader = new StreamReader(filePath);
            return await reader.ReadToEndAsync();
        }
    }
}