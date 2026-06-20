namespace StreetCleaning.Cli;

/// <summary>Resolves the default folder for written solution files (<c>solutions/</c>).</summary>
public static class OutputLocator
{
    public const string FolderName = "solutions";
    public const string SolutionExtension = ".txt";

    public static string ResolveDirectory(string? overridePath = null)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            string full = Path.GetFullPath(overridePath);
            Directory.CreateDirectory(full);
            return full;
        }

        string? root = FindProjectRoot(Directory.GetCurrentDirectory())
            ?? FindProjectRoot(AppContext.BaseDirectory);
        string dir = Path.Combine(root ?? Directory.GetCurrentDirectory(), FolderName);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string DefaultSolutionPath(string instancePath, string? outDir = null)
    {
        string dir = ResolveDirectory(outDir);
        string fileName = Path.GetFileNameWithoutExtension(instancePath) + SolutionExtension;
        return Path.Combine(dir, fileName);
    }

    private static string? FindProjectRoot(string startDir)
    {
        string? dir = startDir;
        for (int depth = 0; depth < 8 && dir is not null; depth++)
        {
            if (Directory.Exists(Path.Combine(dir, DatasetLocator.PrimaryFolderName)) ||
                Directory.Exists(Path.Combine(dir, DatasetLocator.LegacyFolderName)) ||
                File.Exists(Path.Combine(dir, "streetcleaning.config.json")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }
        return null;
    }
}
