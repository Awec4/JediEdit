namespace JediEdit.Tests;

/// <summary>Base for tests that write files. Each test gets its own folder, deleted afterwards.</summary>
public abstract class TempFolderTests : IDisposable
{
    protected readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("jediedit-");

    protected string _dir => _root.FullName;

    public virtual void Dispose()
    {
        try
        {
            _root.Delete(true);
        }
        catch (IOException)
        {
        }
    }

    protected string WriteText(string name, string text)
    {
        string path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }
}
