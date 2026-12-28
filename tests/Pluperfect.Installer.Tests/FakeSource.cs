using System.Security.Cryptography;
using System.Text;

namespace Pluperfect.Installer.Tests;

/// <summary>Releases held in memory, handed out by fingerprint the way <see cref="CarriedRelease"/> does.</summary>
internal sealed class FakeSource : IReleaseSource
{
    public readonly Dictionary<string, byte[]> Contents = [];

    /// <summary>The path of each file asked for.</summary>
    public readonly List<string> Asked = [];

    /// <summary>A release of these files. The first is the program.</summary>
    public ReleaseManifest Release(string name, params (string Path, string Text)[] files)
    {
        foreach (var (_, text) in files)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            Contents[Fingerprint(bytes)] = bytes;
        }

        return new ReleaseManifest("sample", "win-x64", name, "1.0.0", files[0].Path, [.. files.Select(f => Listed(f.Path, f.Text))]);
    }

    /// <summary>Hands out <paramref name="instead"/> wherever <paramref name="text"/> is asked for.</summary>
    public void Damage(string text, string instead) => Contents[Fingerprint(Encoding.UTF8.GetBytes(text))] = Encoding.UTF8.GetBytes(instead);

    public static ReleaseFile Listed(string path, string text) =>
        new(path, Encoding.UTF8.GetByteCount(text), Fingerprint(Encoding.UTF8.GetBytes(text)));

    public Task FetchAsync(ReleaseFile file, string path, Action<long> received, CancellationToken cancel)
    {
        lock (Asked) Asked.Add(file.Path);
        byte[] bytes = Contents[file.Sha256];
        if (Fingerprint(bytes) != file.Sha256) throw new InvalidDataException($"'{file.Path}' is damaged.");
        File.WriteAllBytes(path, bytes);
        received(bytes.Length);
        return Task.CompletedTask;
    }

    private static string Fingerprint(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
