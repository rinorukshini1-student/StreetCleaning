using System.Globalization;

namespace StreetCleaning.Cli;

/// <summary>Console prompts to pick an instance from <c>datasets/</c> and run the solver.</summary>
public static class InteractiveRunner
{
    public static int Run(string[] args)
    {
        string? datasetsDir = null;
        double? timeOverride = null;
        int? seedOverride = null;
        int? workerOverride = null;
        bool verbose = false;
        bool profile = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--datasets-dir": datasetsDir = args[++i]; break;
                case "--time": timeOverride = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seed": seedOverride = int.Parse(args[++i]); break;
                case "--workers": workerOverride = int.Parse(args[++i]); break;
                case "-v": case "--verbose": verbose = true; break;
                case "--profile": profile = true; break;
            }
        }

        string dir = DatasetLocator.Resolve(datasetsDir);
        var files = DatasetLocator.ListInstances(dir);
        if (files.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine("Nuk u gjet asnje instance (.txt) ne folderin:");
            Console.WriteLine($"  {dir}");
            Console.WriteLine();
            Console.WriteLine("Vendos instancat ne datasets/ dhe ekzekuto perseri:");
            Console.WriteLine("  scro");
            Console.WriteLine("  scro interactive");
            return 1;
        }

        Console.WriteLine();
        Console.WriteLine("Street Cleaning — zgjidh instancen");
        Console.WriteLine($"Folder: {dir}");
        Console.WriteLine();

        for (int i = 0; i < files.Count; i++)
            Console.WriteLine($"  {i + 1,2}) {Path.GetFileName(files[i])}");

        Console.WriteLine();
        Console.Write("Shkruaj numrin ose emrin e file-it (q per dalje): ");
        string? input = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(input) ||
            input.Equals("q", StringComparison.OrdinalIgnoreCase) ||
            input.Equals("quit", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("U ndal.");
            return 0;
        }

        string? instPath = ResolveSelection(input, files);
        if (string.IsNullOrEmpty(instPath))
        {
            Console.Error.WriteLine($"Nuk u gjet instance per: '{input}'");
            return 1;
        }

        if (timeOverride is null)
            timeOverride = PromptDouble("Koha ne sekonda", defaultValue: 60);

        if (workerOverride is null)
            workerOverride = PromptInt("Numri i workers", defaultValue: Environment.ProcessorCount);

        var opts = new SolveRunOptions(
            TimeOverride: timeOverride,
            SeedOverride: seedOverride,
            WorkerOverride: workerOverride,
            Verbose: verbose,
            Profile: profile);

        Console.WriteLine();
        Console.WriteLine($"Duke ekzekutuar: {Path.GetFileName(instPath)}");
        Console.WriteLine($"Zgjidhja do te ruhet ne: {OutputLocator.ResolveDirectory()}");
        Console.WriteLine();
        return CommandLine.RunSolve(instPath, opts);
    }

    private static string ResolveSelection(string input, IReadOnlyList<string> files)
    {
        if (int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) &&
            n >= 1 && n <= files.Count)
            return files[n - 1];

        string name = input;
        if (!name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            name += ".txt";

        string exact = files.FirstOrDefault(f =>
            string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)) ?? "";
        if (exact.Length > 0) return exact;

        return files.FirstOrDefault(f =>
            Path.GetFileName(f).StartsWith(input, StringComparison.OrdinalIgnoreCase)) ?? "";
    }

    private static double PromptDouble(string label, double defaultValue)
    {
        Console.Write($"{label} [{defaultValue}]: ");
        string? line = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(line)) return defaultValue;
        return double.Parse(line, CultureInfo.InvariantCulture);
    }

    private static int PromptInt(string label, int defaultValue)
    {
        Console.Write($"{label} [{defaultValue}]: ");
        string? line = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(line)) return defaultValue;
        return int.Parse(line, CultureInfo.InvariantCulture);
    }
}
