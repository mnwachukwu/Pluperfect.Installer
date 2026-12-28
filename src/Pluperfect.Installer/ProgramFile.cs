using System.ComponentModel;
using System.Diagnostics;

namespace Pluperfect.Installer;

/// <summary>Replacing a program once it has closed, and deleting the one that is asking.</summary>
public static class ProgramFile
{
    /// <summary>
    /// Moves <paramref name="with"/> onto <paramref name="program"/>, waiting up to <paramref name="patience"/> for it to close.
    /// A running program still loads parts of itself from its file, so it is never replaced under one.
    /// </summary>
    public static void Replace(string with, string program, TimeSpan patience)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(with, File.GetUnixFileMode(with)
                | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        }

        var waiting = Stopwatch.StartNew();
        while (File.Exists(program) && WhyRunning(program) is { } cause)
        {
            if (waiting.Elapsed >= patience) throw new FileInUseException(Path.GetFileName(program), cause);
            Thread.Sleep(100);
        }

        File.Move(with, program, overwrite: true);
    }

    /// <summary>Deletes a program once it closes, then its folder if nothing else is in it.</summary>
    public static void DeleteAfterExit(string program)
    {
        string folder = Path.GetDirectoryName(program)!;
        if (!OperatingSystem.IsWindows())
        {
            File.Delete(program);
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            return;
        }

        // Tries once a second for half a minute. Without /s, rmdir leaves a folder that still holds something.
        Process.Start(new ProcessStartInfo("cmd.exe",
            $"/d /v:off /c \"(for /l %n in (1,1,30) do if exist \"{program}\" (del /f /q \"{program}\" 2>nul & ping -n 2 127.0.0.1 >nul)) & rmdir \"{folder}\"\"")
        {
            WorkingDirectory = Path.GetTempPath(),
            CreateNoWindow = true,
            UseShellExecute = false,
        })?.Dispose();
    }

    /// <summary>What stops a file from being written to, or null. Windows and Linux refuse to open a running program for writing; macOS does not.</summary>
    internal static IOException? WhyInUse(string path)
    {
        try
        {
            using var _ = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return null;
        }
        catch (IOException e)
        {
            return e;
        }
    }

    private static IOException? WhyRunning(string program) =>
        OperatingSystem.IsMacOS() && Running(p => PathComparison.SameLocation(p, program)) is not null
            ? new IOException("The program is running.")
            : WhyInUse(program);

    /// <summary>The first running program whose path matches, or null.</summary>
    internal static string? Running(Predicate<string> matches)
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is { } program && matches(program)) return program;
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // Another user's process, or one that has just closed.
                }
            }
        }

        return null;
    }
}
