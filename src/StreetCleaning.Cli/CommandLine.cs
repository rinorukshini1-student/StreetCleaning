using System.Globalization;
using StreetCleaning.Core;
using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Graph;
using StreetCleaning.Core.Memetic;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.IO;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Cli;

/// <summary>
/// Command-line front end. Phase 1 exposes the data, scoring and validation tooling:
/// <c>info</c>, <c>validate</c>, <c>score</c>, <c>gen</c> and <c>config</c>. The full
/// <c>solve</c> pipeline is added in later phases.
/// </summary>
public static class CommandLine
{
    public static int Run(string[] args)
    {
        if (args.Length == 0)
            return InteractiveRunner.Run(args);

        try
        {
            return args[0].ToLowerInvariant() switch
            {
                "info" => CmdInfo(args),
                "validate" => CmdValidate(args),
                "score" => CmdScore(args),
                "construct" => CmdConstruct(args),
                "solve" => CmdSolve(args),
                "benchmark" => CmdBenchmark(args),
                "solve-batch" => CmdSolveBatch(args),
                "interactive" or "i" => InteractiveRunner.Run(args[1..]),
                "heavycheck" => CmdHeavyCheck(args),
                "gen" => CmdGen(args),
                "config" => CmdConfig(args),
                "help" or "-h" or "--help" => Help(),
                _ => Unknown(args[0]),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 2;
        }
    }

    private static int Help()
    {
        PrintUsage();
        return 0;
    }

    private static int Unknown(string cmd)
    {
        Console.Error.WriteLine($"Unknown command '{cmd}'.");
        PrintUsage();
        return 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine(
            """
            Street Cleaning Routing Optimizer

            Usage:
              scro                                    (interactive — zgjidh instance nga datasets/)
              scro interactive  [--datasets-dir DIR] [--time S] [--seed S] [--workers N] [-v] [--profile]
              scro info        <instance>
              scro validate    <instance> <submission>
              scro score       <instance> <submission>
              scro construct   <instance> [--strategy NAME] [--all] [--seed S] [--out FILE]
              scro solve       <instance> [--time SECONDS] [--seed S] [--workers N] [--config FILE]
                                   [--out FILE | --out-dir DIR] [-v] [--profile]
              scro benchmark   <instance> [--seeds N] [--time SECONDS] [--seed S] [--workers N] [--config FILE]
              scro solve-batch <directory> [--time SECONDS] [--seed S] [--workers N] [--out-dir DIR] [--config FILE]
              scro gen         <out> [--nodes N] [--streets M] [--vehicles C] [--time T]
                                   [--alpha A] [--seed S]
              scro config      <out> [--preset small|medium|large]

            Instance files: vendos .txt ne folderin datasets/ (ose dataset/ legacy).
            Solution files: ruhen automatikisht ne solutions/ (<instance>.txt).

            Examples:
              scro
              scro interactive --time 30 --workers 4
              scro info datasets/train_a.txt
              scro solve datasets/train_a.txt --time 60
              scro construct dataset/train_a.txt --all
            """);
    }

    private static int CmdInfo(string[] args)
    {
        string path = Require(args, 1, "instance");
        Instance inst = InstanceParser.ParseFile(path);
        var graph = RoadGraph.Build(inst);
        var sp = DijkstraEngine.SingleSource(graph, inst.Depot);

        int reachable = 0;
        foreach (long d in sp.Distance)
            if (d != ShortestPathResult.Unreachable) reachable++;

        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine($"Instance: {inst.Name}");
        Console.WriteLine($"  Nodes (N):        {inst.NodeCount}");
        Console.WriteLine($"  Streets (M):      {inst.StreetCount}");
        Console.WriteLine($"  Vehicles (C):     {inst.VehicleCount} " +
                          $"(S={inst.SmallCount}, M={inst.MediumCount}, L={inst.LargeCount})");
        Console.WriteLine($"  Time limit (T):   {inst.TimeLimit}");
        Console.WriteLine($"  Depot (S):        {inst.Depot}");
        Console.WriteLine($"  Alpha:            {inst.Alpha.ToString(ci)}");
        Console.WriteLine($"  Mandatory:        {inst.MandatoryStreetIds.Length}");
        Console.WriteLine($"  Optional:         {inst.OptionalStreetIds.Length}");
        Console.WriteLine($"  LMax:             {inst.LMax.ToString("F1", ci)} m");
        Console.WriteLine($"  WMax:             {inst.WMax.ToString("F4", ci)} L");
        Console.WriteLine($"  Arcs:             {graph.ArcCount}");
        Console.WriteLine($"  Reachable nodes:  {reachable}/{inst.NodeCount} from depot");

        bool allMandatoryReachable = true;
        foreach (int sid in inst.MandatoryStreetIds)
        {
            var s = inst.Streets[sid];
            if (sp.Distance[s.A] == ShortestPathResult.Unreachable &&
                sp.Distance[s.B] == ShortestPathResult.Unreachable)
            {
                allMandatoryReachable = false;
                break;
            }
        }
        Console.WriteLine($"  Mandatory reach:  {(allMandatoryReachable ? "OK" : "SOME UNREACHABLE")}");

        // Per-capacity-class mandatory workload and a feasibility lower bound on vehicle counts.
        long[] mandTime = new long[31];
        int[] mandCnt = new int[31];
        foreach (int sid in inst.MandatoryStreetIds)
        {
            var s = inst.Streets[sid];
            mandTime[s.Requirement] += s.TraversalTime;
            mandCnt[s.Requirement]++;
        }
        Console.WriteLine($"  Mandatory by requirement (count, sumTraversal, minRoutes=ceil(sumT/T)):");
        foreach (int req in new[] { 30, 20, 10 })
        {
            int min = mandTime[req] == 0 ? 0 : (int)Math.Ceiling((double)mandTime[req] / inst.TimeLimit);
            Console.WriteLine($"    req {req}: count={mandCnt[req],-3} sumTraversal={mandTime[req],-8} minRoutes>={min}");
        }
        Console.WriteLine($"  Fleet capability: Large>=req30 only; Large can serve req30 streets. " +
                          $"Large={inst.LargeCount}, Large+Medium={inst.LargeCount + inst.MediumCount}");
        return 0;
    }

    private static int CmdValidate(string[] args)
    {
        string instPath = Require(args, 1, "instance");
        string solPath = Require(args, 2, "submission");
        Instance inst = InstanceParser.ParseFile(instPath);
        Solution sol = SolutionReader.ParseFile(solPath, inst);
        var report = new Validator(inst).Validate(sol);
        Console.Write(report.Format());
        return report.IsValid ? 0 : 3;
    }

    private static int CmdScore(string[] args)
    {
        string instPath = Require(args, 1, "instance");
        string solPath = Require(args, 2, "submission");
        Instance inst = InstanceParser.ParseFile(instPath);
        Solution sol = SolutionReader.ParseFile(solPath, inst);
        var report = new Validator(inst).Validate(sol);
        Console.WriteLine(report.OfficialScore.ToString("F6", CultureInfo.InvariantCulture));
        return report.IsValid ? 0 : 3;
    }

    private static int CmdSolve(string[] args)
    {
        string instPath = Require(args, 1, "instance");
        return RunSolve(instPath, ParseSolveOptions(args, startIndex: 2));
    }

    internal static int RunSolve(string instPath, SolveRunOptions opts)
    {
        var logger = new ConsoleLogger(opts.Verbose ? LogLevel.Debug : LogLevel.Info);
        Instance inst = InstanceParser.ParseFile(instPath);
        SolverConfig cfg = opts.ConfigPath is not null ? SolverConfig.Load(opts.ConfigPath) : SolverConfig.Default();
        if (opts.TimeOverride is not null) cfg.GlobalTimeLimitSeconds = opts.TimeOverride.Value;
        if (opts.SeedOverride is not null) cfg.Seed = opts.SeedOverride.Value;
        if (opts.WorkerOverride is not null) cfg.WorkerCount = Math.Max(1, opts.WorkerOverride.Value);
        if (opts.Profile) cfg.EnableProfiling = true;

        var solver = new HybridSolver(inst, cfg, logger);

        var ci = CultureInfo.InvariantCulture;
        using var budget = TimeBudget.FromSeconds(cfg.GlobalTimeLimitSeconds);
        MemeticResult result = solver.Solve(budget);

        var ctx = SolverContext.Build(inst, prewarm: false);

        var validator = new Validator(inst, ctx.Graph);
        var report = validator.Validate(result.Solution);

        Console.WriteLine($"Instance: {inst.Name}  size={solver.SizeClass}  alpha={inst.Alpha.ToString("F2", ci)}  " +
                          $"streets={inst.StreetCount}  vehicles={inst.VehicleCount}  " +
                          $"workers={cfg.WorkerCount}");
        Console.WriteLine($"Generations={result.Generations}  Evaluations={result.Evaluations}  " +
                          $"Elite={result.Elite.Count}");
        Console.WriteLine($"Score = {report.OfficialScore.ToString("F6", ci)}  " +
                          $"(Coverage={result.Score.Coverage.ToString("F4", ci)}, " +
                          $"Efficiency={result.Score.Efficiency.ToString("F4", ci)}, " +
                          $"Streets={result.Score.CleanedStreetCount})");
        Console.WriteLine($"Valid: {(report.IsValid ? "YES" : "NO")}");
        if (result.Profile is not null)
            Console.WriteLine(result.Profile.Format());
        if (!report.IsValid)
        {
            Console.Error.WriteLine(report.Format());
            return 3;
        }

        string outPath = opts.OutPath ?? OutputLocator.DefaultSolutionPath(instPath, opts.OutDir);
        var writeReport = SolutionWriter.WriteValidatedFile(outPath, result.Solution, validator);
        if (!writeReport.IsValid) { Console.Error.WriteLine("Refused to write invalid solution."); return 3; }
        Console.WriteLine($"Zgjidhja u ruajt ne: {outPath}");
        return 0;
    }

    private static SolveRunOptions ParseSolveOptions(string[] args, int startIndex)
    {
        string? outPath = null;
        string? outDir = null;
        string? configPath = null;
        double? timeOverride = null;
        int? seedOverride = null;
        int? workerOverride = null;
        bool verbose = false;
        bool profile = false;
        for (int i = startIndex; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out": outPath = args[++i]; break;
                case "--out-dir": outDir = args[++i]; break;
                case "--config": configPath = args[++i]; break;
                case "--time": timeOverride = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seed": seedOverride = int.Parse(args[++i]); break;
                case "--workers": workerOverride = int.Parse(args[++i]); break;
                case "-v": case "--verbose": verbose = true; break;
                case "--profile": profile = true; break;
            }
        }
        return new SolveRunOptions(outPath, outDir, configPath, timeOverride, seedOverride, workerOverride, verbose, profile);
    }

    private static int CmdBenchmark(string[] args)
    {
        string instPath = Require(args, 1, "instance");
        string? configPath = null;
        double? timeOverride = null;
        int? seedOverride = null;
        int? workerOverride = null;
        int seeds = 3;
        for (int i = 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--config": configPath = args[++i]; break;
                case "--time": timeOverride = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seed": seedOverride = int.Parse(args[++i]); break;
                case "--workers": workerOverride = int.Parse(args[++i]); break;
                case "--seeds": seeds = Math.Max(1, int.Parse(args[++i])); break;
            }
        }

        Instance inst = InstanceParser.ParseFile(instPath);
        SolverConfig cfg = configPath is not null ? SolverConfig.Load(configPath) : SolverConfig.Default();
        if (timeOverride is not null) cfg.GlobalTimeLimitSeconds = timeOverride.Value;
        if (seedOverride is not null) cfg.Seed = seedOverride.Value;
        if (workerOverride is not null) cfg.WorkerCount = Math.Max(1, workerOverride.Value);

        double perSeed = cfg.GlobalTimeLimitSeconds;
        var report = BenchmarkRunner.Run(inst, cfg, seeds, perSeed, new ConsoleLogger(LogLevel.Info));

        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine($"Benchmark: {report.InstanceName}  seeds={seeds}  time/seed={perSeed:F1}s");
        Console.WriteLine($"  Best={report.Best.ToString("F6", ci)}  " +
                          $"Avg={report.Average.ToString("F6", ci)}  " +
                          $"Worst={report.Worst.ToString("F6", ci)}");
        Console.WriteLine($"  Runtime={report.RuntimeSeconds.ToString("F1", ci)}s  " +
                          $"Evaluations={report.Evaluations}  Generations={report.Generations}");
        if (report.PeakMemoryBytes > 0)
            Console.WriteLine($"  PeakMemory={report.PeakMemoryBytes / (1024.0 * 1024.0):F1} MiB");
        foreach (double s in report.Scores)
            Console.WriteLine($"    seed score: {s.ToString("F6", ci)}");
        return 0;
    }

    private static int CmdSolveBatch(string[] args)
    {
        string dir = Require(args, 1, "directory");
        string? outDir = null;
        string? configPath = null;
        double? timeOverride = null;
        int? seedOverride = null;
        int? workerOverride = null;
        for (int i = 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out-dir": outDir = args[++i]; break;
                case "--config": configPath = args[++i]; break;
                case "--time": timeOverride = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seed": seedOverride = int.Parse(args[++i]); break;
                case "--workers": workerOverride = int.Parse(args[++i]); break;
            }
        }

        if (!Directory.Exists(dir))
            throw new DirectoryNotFoundException($"Directory not found: {dir}");

        string[] files = Directory.GetFiles(dir, "*.txt")
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (files.Length == 0)
            throw new InvalidOperationException($"No .txt instances in {dir}.");

        outDir ??= OutputLocator.ResolveDirectory();
        Directory.CreateDirectory(outDir);
        Console.WriteLine($"Zgjidhjet do te ruhen ne: {outDir}");

        int failed = 0;
        var ci = CultureInfo.InvariantCulture;
        foreach (string path in files)
        {
            Instance inst = InstanceParser.ParseFile(path);
            SolverConfig cfg = configPath is not null ? SolverConfig.Load(configPath) : SolverConfig.Default();
            if (timeOverride is not null) cfg.GlobalTimeLimitSeconds = timeOverride.Value;
            if (seedOverride is not null) cfg.Seed = seedOverride.Value;
            if (workerOverride is not null) cfg.WorkerCount = Math.Max(1, workerOverride.Value);

            var solver = new HybridSolver(inst, cfg);
            using var budget = TimeBudget.FromSeconds(cfg.GlobalTimeLimitSeconds);
            MemeticResult result = solver.Solve(budget);

            var ctx = SolverContext.Build(inst, prewarm: false);
            var validator = new Validator(inst, ctx.Graph);
            var report = validator.Validate(result.Solution);
            Console.WriteLine($"{inst.Name,-12} score={report.OfficialScore.ToString("F6", ci)}  " +
                              $"valid={(report.IsValid ? "YES" : "NO")}  size={solver.SizeClass}");

            if (!report.IsValid) { failed++; continue; }

            string solPath = Path.Combine(outDir, Path.GetFileNameWithoutExtension(path) + OutputLocator.SolutionExtension);
            SolutionWriter.WriteValidatedFile(solPath, result.Solution, validator);
            Console.WriteLine($"  -> {solPath}");
        }

        return failed > 0 ? 3 : 0;
    }

    // Diagnostic: is the heavy (req-30) mandatory workload routable within the Large fleet & T?
    private static int CmdHeavyCheck(string[] args)
    {
        string instPath = Require(args, 1, "instance");
        Instance inst = InstanceParser.ParseFile(instPath);
        var ctx = SolverContext.Build(inst);
        var sp = ctx.ShortestPaths;
        long Cap(long d) => d == ShortestPathResult.Unreachable ? 1_000_000_000L : d;

        var heavy = inst.MandatoryStreetIds.Where(s => inst.Streets[s].Requirement == 30).ToList();
        int k = inst.LargeCount;
        Console.WriteLine($"Heavy mandatory={heavy.Count}, Large vehicles={k}, T={inst.TimeLimit}");
        if (heavy.Count == 0) { Console.WriteLine("No heavy mandatory; trivially fine."); return 0; }

        long RouteTime(List<int> ids)
        {
            if (ids.Count == 0) return 0;
            // NN order from depot, then a couple of 2-opt-ish passes via best-orientation chaining.
            var seq = new TaskSequencer(inst, ctx.Catalog, sp).NearestNeighbour(ids, inst.Depot);
            long t = Cap(sp.Distance(inst.Depot, ctx.Catalog.Entry(seq[0])));
            for (int i = 0; i < seq.Count; i++)
            {
                t += ctx.Catalog.TraversalTime(seq[i]);
                if (i > 0) t += Cap(sp.Distance(ctx.Catalog.Exit(seq[i - 1]), ctx.Catalog.Entry(seq[i])));
            }
            t += Cap(sp.Distance(ctx.Catalog.Exit(seq[^1]), inst.Depot));
            return t;
        }

        long bestMakespan = long.MaxValue;
        int n = heavy.Count;
        if (k == 2 && n <= 20)
        {
            for (int mask = 0; mask < (1 << n); mask++)
            {
                var a = new List<int>(); var b = new List<int>();
                for (int i = 0; i < n; i++) ((mask >> i & 1) == 0 ? a : b).Add(heavy[i]);
                long mk = Math.Max(RouteTime(a), RouteTime(b));
                if (mk < bestMakespan) bestMakespan = mk;
            }
        }
        else
        {
            bestMakespan = RouteTime(heavy); // single-route lower-ish estimate
        }

        Console.WriteLine($"Best heavy makespan over {k} Large routes ~ {bestMakespan} (T={inst.TimeLimit}) => " +
                          (bestMakespan <= inst.TimeLimit ? "FEASIBLE heavy split exists" : "heavy split EXCEEDS T"));
        return 0;
    }

    private static int CmdConstruct(string[] args)
    {
        string instPath = Require(args, 1, "instance");
        string? strategyName = null;
        string? outPath = null;
        bool all = false;
        int seed = 12345;
        for (int i = 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--strategy": strategyName = args[++i]; break;
                case "--out": outPath = args[++i]; break;
                case "--all": all = true; break;
                case "--seed": seed = int.Parse(args[++i]); break;
            }
        }

        Instance inst = InstanceParser.ParseFile(instPath);
        var ctx = SolverContext.Build(inst);
        var pipeline = new ConstructionPipeline(ctx);
        var validator = new Validator(inst, ctx.Graph);
        var ci = CultureInfo.InvariantCulture;

        IEnumerable<ConstructionStrategy> strategies;
        if (all)
            strategies = Enum.GetValues<ConstructionStrategy>();
        else if (strategyName is not null)
            strategies = new[] { Enum.Parse<ConstructionStrategy>(strategyName, ignoreCase: true) };
        else
            strategies = new[] { ConstructionStrategy.RuralPostman };

        ConstructionResult? best = null;
        ConstructionStrategy bestStrategy = default;

        foreach (var strategy in strategies)
        {
            var rng = new Rng(seed);
            var generator = new GiantTourGenerator(inst, ctx.Catalog, ctx.ShortestPaths, rng);
            var tour = generator.Build(strategy);
            var result = pipeline.Run(tour);
            var report = validator.Validate(result.Solution);
            double official = report.OfficialScore;

            Console.WriteLine($"{strategy,-24} score={official.ToString("F6", ci)}  " +
                              $"feasible={report.IsValid}  routes={result.Split.Routes.Count}  " +
                              $"tourTasks={result.Tour.Count}  coverage={result.Score.Coverage.ToString("F4", ci)}  " +
                              $"eff={result.Score.Efficiency.ToString("F4", ci)}");

            if (report.IsValid && (best is null || official > validator.Validate(best.Solution).OfficialScore))
            {
                best = result;
                bestStrategy = strategy;
            }
        }

        if (best is null)
        {
            Console.Error.WriteLine("No feasible solution constructed.");
            return 3;
        }

        var finalReport = validator.Validate(best.Solution);
        Console.WriteLine();
        Console.WriteLine($"Best strategy: {bestStrategy} -> score {finalReport.OfficialScore.ToString("F6", ci)}");

        if (outPath is not null)
        {
            var writeReport = SolutionWriter.WriteValidatedFile(outPath, best.Solution, validator);
            if (!writeReport.IsValid)
            {
                Console.Error.WriteLine("Refused to write infeasible solution.");
                return 3;
            }
            Console.WriteLine($"Wrote solution to {outPath}.");
        }

        return 0;
    }

    private static int CmdGen(string[] args)
    {
        string outPath = Require(args, 1, "output path");
        var opts = new GeneratorOptions();
        for (int i = 2; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "--nodes": opts.Nodes = int.Parse(args[++i]); break;
                case "--streets": opts.Streets = int.Parse(args[++i]); break;
                case "--vehicles": opts.Vehicles = int.Parse(args[++i]); break;
                case "--time": opts.TimeLimit = int.Parse(args[++i]); break;
                case "--alpha": opts.Alpha = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seed": opts.Seed = int.Parse(args[++i]); break;
            }
        }

        InstanceGenerator.GenerateToFile(outPath, opts);
        Console.WriteLine($"Wrote instance to {outPath} (N={opts.Nodes}, M={opts.Streets}, seed={opts.Seed}).");
        return 0;
    }

    private static int CmdConfig(string[] args)
    {
        string outPath = Require(args, 1, "output path");
        string? preset = null;
        for (int i = 2; i < args.Length - 1; i++)
        {
            if (args[i] == "--preset") preset = args[++i];
        }

        SolverConfig cfg = preset?.ToLowerInvariant() switch
        {
            "small" => SolverPresets.Small(),
            "medium" => SolverPresets.Medium(),
            "large" => SolverPresets.Large(),
            _ => SolverConfig.Default(),
        };
        cfg.Save(outPath);
        Console.WriteLine($"Wrote {(preset ?? "default")} configuration to {outPath}.");
        return 0;
    }

    private static string Require(string[] args, int index, string name)
    {
        if (index >= args.Length)
            throw new ArgumentException($"Missing required argument: {name}.");
        return args[index];
    }
}

internal sealed record SolveRunOptions(
    string? OutPath = null,
    string? OutDir = null,
    string? ConfigPath = null,
    double? TimeOverride = null,
    int? SeedOverride = null,
    int? WorkerOverride = null,
    bool Verbose = false,
    bool Profile = false);
