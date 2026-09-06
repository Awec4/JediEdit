using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace JediEdit.Models
{
    public class Mbch : File
    {
        public string Comments { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Weapons { get; set; } = string.Empty;
        public string Saber1 { get; set; } = string.Empty;
        public string Saber2 { get; set; } = string.Empty;
        public string SaberStyle { get; set; } = string.Empty;
        public string Attributes { get; set; } = string.Empty;
        public string ForcePowers { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;


        public Mbch(string fileName) : base(string.Empty, fileName)
        {
            if (fileName != null)
            {
                using StreamReader reader = new(fileName);
                var fileContent = reader.ReadToEnd();
                // TODO: Process file content
            }
        }

        public Mbch(string originArchive, ZipArchiveEntry zipArchiveEntry) : base(originArchive, zipArchiveEntry.FullName)
        {
            using StreamReader reader = new StreamReader(zipArchiveEntry.Open());
            string? line = reader.ReadLine();
            while (line != null)
            {
                if (line.Contains("Description"))
                {
                    var sb = new StringBuilder();
                    var trueStart = line.Split("\"");
                    sb.AppendLine(trueStart[1]);
                    line = reader.ReadLine();
                    while (line != null)
                    {
                        if (line.Contains('"'))
                        {
                            var trueEnd = line.Split("\"");
                            sb.AppendLine(trueEnd[0]);
                            break;
                        }
                        else
                        {
                            sb.AppendLine(line);
                        }
                        line = reader.ReadLine();
                    }
                    Description = sb.ToString();
                } else
                {
                    HandleLine(line);
                }
                line = reader.ReadLine();
            }
        }

        public void HandleLine(string line)
        {
            var trimmedLine = line.Trim();
            if (trimmedLine == String.Empty || trimmedLine == "{")
            {
                return;
            }
            if (trimmedLine.StartsWith("//"))
            {
                Comments += line + Environment.NewLine;
                return;
            }
            string pattern = @"(\w+)\s+(.+)";
            Regex r = new Regex(pattern, RegexOptions.IgnoreCase);
            Match m = r.Match(trimmedLine);
            if (m.Success) {
                var property = m.Groups[1];
                switch (property.Value.ToLowerInvariant())
                {
                    case "name":
                        Name = m.Groups[2].Value;
                        return;
                    case "weapons":
                        Weapons = m.Groups[2].Value;
                        return;
                    case "saber1":
                        Saber1 = m.Groups[2].Value;
                        return;
                    case "saber2":
                        Saber2 = m.Groups[2].Value;
                        return;
                    case "saberstyle":
                        SaberStyle = m.Groups[2].Value;
                        return;
                    case "attributes":
                        Attributes = m.Groups[2].Value;
                        return;
                    case "forcepowers":
                        ForcePowers = m.Groups[2].Value;
                        return;
                    default:
                        return;
                }
            }
        }
    }
}
