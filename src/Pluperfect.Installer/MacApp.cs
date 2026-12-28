using System.Net;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace Pluperfect.Installer;

/// <summary>The parts of a macOS app, and the small app in Applications that starts another program.</summary>
public static partial class MacApp
{
    public const string Info = "Contents/Info.plist";
    public const string Programs = "Contents/MacOS";
    public const string Resources = "Contents/Resources";
    public const string Icon = Resources + "/AppIcon.icns";

    private const string Starter = "start";

    /// <summary>The Info.plist every app here is made from.</summary>
    public static string Template
    {
        get
        {
            using var file = typeof(MacApp).Assembly.GetManifestResourceStream("Info.plist")!;
            using var reader = new StreamReader(file);
            return reader.ReadToEnd();
        }
    }

    public static string Plist(string template, string program, string name, string version, string identifier) =>
        template.Replace("@EXECUTABLE@", SecurityElement.Escape(program), StringComparison.Ordinal)
            .Replace("@DISPLAYNAME@", SecurityElement.Escape(name), StringComparison.Ordinal)
            .Replace("@VERSION@", SecurityElement.Escape(version), StringComparison.Ordinal)
            .Replace("@IDENTIFIER@", SecurityElement.Escape(identifier), StringComparison.Ordinal);

    /// <summary>
    /// An XML Info.plist that also says the app opens <paramref name="types"/>. Throws <see cref="InvalidDataException"/> for a binary
    /// one, and for one that lists file types already.
    /// </summary>
    public static string WithFileTypes(string plist, IReadOnlyList<SetupFileType> types)
    {
        if (types.Count == 0) return plist;
        if (plist.StartsWith("bplist", StringComparison.Ordinal)) throw new InvalidDataException("The app's Info.plist is binary. File types need an XML one.");
        if (plist.Contains("<key>CFBundleDocumentTypes</key>", StringComparison.Ordinal))
            throw new InvalidDataException("The app's Info.plist lists file types already. List them there, or in the installer, not both.");

        int end = plist.LastIndexOf("</dict>", StringComparison.Ordinal);
        if (end < 0) throw new InvalidDataException("The app's Info.plist cannot be read.");

        var list = new StringBuilder("  <key>CFBundleDocumentTypes</key>\n  <array>\n");
        foreach (var type in types)
        {
            list.Append("    <dict>\n")
                .Append("      <key>CFBundleTypeName</key>\n      <string>").Append(SecurityElement.Escape(type.Description)).Append("</string>\n")
                .Append("      <key>CFBundleTypeRole</key>\n      <string>Editor</string>\n")
                .Append("      <key>CFBundleTypeExtensions</key>\n      <array>\n        <string>")
                .Append(SecurityElement.Escape(type.Extension.TrimStart('.'))).Append("</string>\n      </array>\n")
                .Append("    </dict>\n");
        }

        list.Append("  </array>\n");
        return plist[..end] + list + plist[end..];
    }

    /// <summary>The program an app's Info.plist starts, or null when it names none.</summary>
    public static string? ExecutableOf(string plist) =>
        Executable().Match(plist) is { Success: true } found ? WebUtility.HtmlDecode(found.Groups[1].Value) : null;

    /// <summary>Adds <c>name.app</c> to <paramref name="folder"/>, leaving alone an app of that name that starts some other program that is still there.</summary>
    public static void AddStarter(string folder, string name, string program, string plist, Stream? icon)
    {
        string app = Path.Combine(folder, name + ".app");
        if (Directory.Exists(app) && (TargetOf(app) is not { } target || (File.Exists(target) && !PathComparison.SameLocation(target, program)))) return;

        Directory.CreateDirectory(Path.Combine(app, Programs));
        Directory.CreateDirectory(Path.Combine(app, Resources));
        File.WriteAllText(Path.Combine(app, Info), plist);
        if (icon is not null)
        {
            using var to = File.Create(Path.Combine(app, Icon));
            icon.CopyTo(to);
        }

        string starter = Path.Combine(app, Programs, Starter);
        File.WriteAllText(starter, $"#!/bin/sh\nexec '{program.Replace("'", @"'\''", StringComparison.Ordinal)}' \"$@\"\n");
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(starter, PortableArchive.Runnable);
    }

    /// <summary>The name the starter's Info.plist gives as its program.</summary>
    public static string StarterProgram => Starter;

    public static void RemoveStarter(string folder, string name, string program)
    {
        string app = Path.Combine(folder, name + ".app");
        if (TargetOf(app) is { } target && PathComparison.SameLocation(target, program)) Directory.Delete(app, recursive: true);
    }

    public static string? TargetOf(string app)
    {
        string starter = Path.Combine(app, Programs, Starter);
        if (!File.Exists(starter)) return null;
        var found = Exec().Match(File.ReadAllText(starter));
        return found.Success ? found.Groups[1].Value.Replace(@"'\''", "'", StringComparison.Ordinal) : null;
    }

    /// <summary>The <c>.app</c> folder a path is inside, or null.</summary>
    public static string? AppOf(string path)
    {
        for (string? folder = Path.GetDirectoryName(path); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (folder.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) return folder;
        }

        return null;
    }

    [GeneratedRegex("""\A#!/bin/sh\nexec '((?:[^']|'\\'')*)' "\$@"\n\z""")]
    private static partial Regex Exec();

    [GeneratedRegex(@"<key>CFBundleExecutable</key>\s*<string>([^<]*)</string>")]
    private static partial Regex Executable();
}
