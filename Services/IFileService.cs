using JediEdit.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace JediEdit.Services
{
    public interface IFileService
    {
        IEnumerable<Mbch> OpenZipFile(string filePath);
        Task<string> OpenTextFileAsync(string filePath);
    }
}