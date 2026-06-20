namespace StreetCleaning.Cli;

/// <summary>Locates instance files under <c>datasets/</c> (or legacy <c>dataset/</c>).</summary>
public static class DatasetLocator
{
    public const string PrimaryFolderName = "datasets";
    public const string LegacyFolderName = "dataset";

    /// <summary>Resolves the datasets directory, creating <c>datasets/</c> if missing.</summary>
    public static string Resolve(string? overridePath = null)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            string full = Path.GetFullPath(overridePath);
            Directory.CreateDirectory(full);
            return full;
        }

        string? fromCwd = FindBestFrom(Directory.GetCurrentDirectory());
        if (fromCwd is not null) return fromCwd;

        string? fromExe = FindBestFrom(AppContext.BaseDirectory);
        if (fromExe is not null) return fromExe;

        string fallback = Path.Combine(Directory.GetCurrentDirectory(), PrimaryFolderName);
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    /// <summary>Lists <c>.txt</c> instance files in the folder (non-recursive).</summary>
    public static IReadOnlyList<string> ListInstances(string directory)
    {
        if (!Directory.Exists(directory)) return Array.Empty<string>();
        return Directory.GetFiles(directory, "*.txt", SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string? FindBestFrom(string startDir)
    {
        string? dir = startDir;
        string? emptyPrimary = null;
        for (int depth = 0; depth < 8 && dir is not null; depth++)
        {
            string primary = Path.Combine(dir, PrimaryFolderName);
            if (Directory.Exists(primary))
            {
                if (ListInstances(primary).Count > 0) return primary;
                emptyPrimary ??= primary;
            }

            string legacy = Path.Combine(dir, LegacyFolderName);
            if (Directory.Exists(legacy) && ListInstances(legacy).Count > 0)
                return legacy;

            dir = Directory.GetParent(dir)?.FullName;
        }

        return emptyPrimary;
    }
}
