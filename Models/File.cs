using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace JediEdit.Models
{
    public class File(string originArchive, string fileName)
    {
        public string OriginArchivePath { get; } = originArchive;

        public string FileName { get; } = fileName;
    }
}
