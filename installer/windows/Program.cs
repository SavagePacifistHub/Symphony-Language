using System.IO.Compression;
using System.Reflection;

internal static class Program
{
    private static readonly string[] PackageFiles =
        ["symphony.exe", "LICENSE", "README.md", "DOTNET-LICENSE.txt", "DOTNET-THIRD-PARTY-NOTICES.txt"];
    private const string Marker = ".symphony-install";
    private const string Signature = "Symphony 0.2.0 installer";
    private const string Help = """
        Symphony 0.2.0 Setup (Windows AMD64)
        Usage: Symphony-0.2.0-windows-x64-setup.exe [--prefix DIR] [--no-path] [--uninstall]
        Default: %LOCALAPPDATA%\Programs\Symphony
        Installs for the current user without administrator access.
        --no-path leaves the user's PATH unchanged.
        --uninstall removes only the files managed by this installer.
        """;

    public static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows()) return 2;
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "Symphony");
            var noPath = false;
            var uninstall = false;
            var prefixSeen = false;
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--prefix" when !prefixSeen && i + 1 < args.Length:
                        root = args[++i];
                        prefixSeen = true;
                        break;
                    case "--no-path" when !noPath:
                        noPath = true;
                        break;
                    case "--uninstall" when !uninstall:
                        uninstall = true;
                        break;
                    case "--help":
                    case "-h":
                        Console.WriteLine(Help);
                        return 0;
                    default:
                        Console.Error.WriteLine(Help);
                        return 2;
                }
            }

            root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root) || root.Length <= 3 ||
                root.IndexOf(';') >= 0)
                throw new IOException("Choose a dedicated installation directory.");
            RejectReparsePoint(root);
            var marker = Path.Combine(root, Marker);
            RejectReparsePoint(marker);
            var owned = File.Exists(marker);
            var pathAdded = false;
            if (owned)
            {
                var lines = File.ReadAllLines(marker);
                if (lines.Length != 2 || lines[0] is not ("Symphony 0.1.52 installer" or "Symphony 0.1.53 installer" or Signature) || lines[1] is not ("path=0" or "path=1"))
                    throw new IOException("Unrecognized installation marker; refusing to alter this directory.");
                pathAdded = lines[1] == "path=1";
            }

            if (uninstall)
            {
                if (!owned) throw new IOException("No managed Symphony installation was found.");
                foreach (var name in PackageFiles) RejectReparsePoint(Path.Combine(root, name));
                foreach (var name in PackageFiles) File.Delete(Path.Combine(root, name));
                if (!noPath && pathAdded) RemoveUserPath(root);
                File.Delete(marker);
                if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root);
                Console.WriteLine("Symphony removed. Unrelated files have been preserved.");
                return 0;
            }

            if (Directory.Exists(root) && !owned && Directory.EnumerateFileSystemEntries(root).Any())
                throw new IOException("The installation directory is not empty. Choose another directory.");
            Directory.CreateDirectory(root);
            foreach (var name in PackageFiles) RejectReparsePoint(Path.Combine(root, name));
            using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("Symphony.Payload")
                ?? throw new IOException("Installer payload is missing.");
            using var archive = new ZipArchive(payload, ZipArchiveMode.Read);
            if (archive.Entries.Count != PackageFiles.Length ||
                !PackageFiles.All(name => archive.Entries.Count(e => e.FullName == name) == 1) ||
                archive.Entries.Sum(e => e.Length) > 200_000_000)
                throw new IOException("Invalid installer payload.");
            // Write the ownership marker first, allowing a failed installation to be recovered or uninstalled.
            File.WriteAllLines(marker, [Signature, pathAdded ? "path=1" : "path=0"]);
            foreach (var entry in archive.Entries)
            {
                var target = Path.Combine(root, entry.FullName);
                var temp = Path.Combine(root, "." + entry.FullName + "." + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using (var input = entry.Open())
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        input.CopyTo(output);
                    File.Move(temp, target, true);
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }
            if (!noPath) pathAdded = AddUserPath(root) || pathAdded;
            File.WriteAllLines(marker, [Signature, pathAdded ? "path=1" : "path=0"]);
            Console.WriteLine($"Symphony installed at {root}");
            Console.WriteLine(noPath ? "PATH was left unchanged." : "Open a new terminal to use symphony.");
            Console.WriteLine("To uninstall, run this installer again with --uninstall (and the same --prefix, if used).");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or NotSupportedException or System.Security.SecurityException)
        {
            Console.Error.WriteLine("Symphony setup: " + ex.Message);
            return 1;
        }
    }

    private static void RejectReparsePoint(string path)
    {
        // File.Exists is false for some dangling links; GetAttributes checks the link itself.
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse-point installation targets are not supported.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private static bool AddUserPath(string root)
    {
        var before = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
        var parts = before.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => string.Equals(p.Trim().TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase)))
            return false;
        Environment.SetEnvironmentVariable("Path", before.TrimEnd(';') + (before.Length == 0 ? "" : ";") + root,
            EnvironmentVariableTarget.User);
        return true;
    }

    private static void RemoveUserPath(string root)
    {
        var before = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
        var parts = before.Split(';');
        var cleaned = parts.Where(p => !string.Equals(p.Trim().TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase));
        Environment.SetEnvironmentVariable("Path", string.Join(';', cleaned), EnvironmentVariableTarget.User);
    }
}
