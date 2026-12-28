namespace Pluperfect.Installer.Tests;

/// <summary>A fresh folder under the temp folder, deleted with everything in it.</summary>
internal sealed class TempFolder : IDisposable
{
    /// <summary>The accent and the ampersand are what a folder name can hold that a Windows command trips over.</summary>
    public TempFolder(string name) =>
        Path = System.IO.Path.Combine(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()), $"pluperfect & {name} é {Guid.NewGuid():N}");

    public string Path { get; }

    public string this[string relative] => System.IO.Path.Combine(Path, relative);

    public TempFolder Make()
    {
        Directory.CreateDirectory(Path);
        return this;
    }

    public void Save(string relative, string text)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(this[relative])!);
        File.WriteAllText(this[relative], text);
    }

    public void Dispose()
    {
        if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
    }
}
