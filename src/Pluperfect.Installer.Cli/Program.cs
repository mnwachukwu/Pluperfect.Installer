namespace Pluperfect.Installer.Cli;

internal static class Program
{
    private const string Name = "pluperfect-installer";

    private const string Usage = """
        Usage: pluperfect-installer build <project> [options]

        Makes an app's installers from its .installer project.

        Options:
          --version <version>     The version to make, in place of the project's.
          --platform <platform>   win-x64, osx-x64, or linux-x64. Repeat it for more than one.
                                  Every platform in the project when left out.
          --setup <folder>        The setup programs, in a folder for each platform.
                                  The setup folder beside this program when left out.
          --out <folder>          Where the installers go, in place of the project's.
        """;

    public static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            foreach (string line in e.Message.Split(Environment.NewLine)) Console.Error.WriteLine($"{Name}: error: {line}");
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h")
        {
            Console.WriteLine(Usage);
            return args.Length == 0 ? 1 : 0;
        }

        if (args[0] != "build") throw new InvalidDataException($"'{args[0]}' is not a command. Run {Name} --help to see how it is used.");

        string? path = null, version = null, setup = null, output = null;
        var platforms = new List<string>();
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--version": version = Value(args, ref i); break;
                case "--platform": platforms.Add(Value(args, ref i)); break;
                case "--setup": setup = Value(args, ref i); break;
                case "--out": output = Value(args, ref i); break;
                case var option when option.StartsWith('-'): throw new InvalidDataException($"'{option}' is not an option.");
                case var file when path is null: path = file; break;
                default: throw new InvalidDataException($"Name one project. '{args[i]}' is a second.");
            }
        }

        if (path is null) throw new InvalidDataException("Name the project to build.");
        path = Path.GetFullPath(path);
        var project = InstallerProject.Load(path);
        if (output is not null) project = project with { Output = project.Output with { Folder = Path.GetFullPath(output) } };

        var made = InstallerBuilder.Build(project, Path.GetDirectoryName(path)!, Path.GetFullPath(setup ?? InstallerBuilder.SetupProgramsBesideThisProgram),
            version, platforms.Count > 0 ? platforms : null, Console.WriteLine);
        Console.WriteLine($"Made {made.Count} installer{(made.Count == 1 ? "" : "s")}.");
        return 0;
    }

    private static string Value(string[] args, ref int i) =>
        ++i < args.Length ? args[i] : throw new InvalidDataException($"{args[i - 1]} needs a value after it.");
}
