namespace Pluperfect.Installer;

/// <summary>Where a release's files come from. A file that cannot be trusted is an <see cref="InvalidDataException"/>.</summary>
public interface IReleaseSource
{
    /// <summary>Puts a file at <paramref name="path"/> once it matches its fingerprint. <paramref name="received"/> gets each change in the bytes held.</summary>
    Task FetchAsync(ReleaseFile file, string path, Action<long> received, CancellationToken cancel);
}
