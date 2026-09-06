using JediEdit.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace JediEdit.Models
{
    public class FileDataStore
    {
        private static FileDataStore? _instance;
        public static FileDataStore Instance => _instance ??= new FileDataStore();

        public ObservableCollection<Mbch> MbchFiles { get; } = new();

        private FileDataStore() { }

        public void AddMbchFiles(IEnumerable<Mbch> files)
        {
            foreach (var file in files)
            {
                MbchFiles.Add(file);
            }
        }

        public void ClearMbchFiles()
        {
            MbchFiles.Clear();
        }
    }
}