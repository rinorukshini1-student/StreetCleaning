using StreetCleaning.Core.IO;
using StreetCleaning.Core.Model;

namespace StreetCleaning.Tests;

/// <summary>Shared fixtures: the canonical README example instance and submission.</summary>
public static class TestData
{
    // Real instances (and the README example) omit the coordinate section: header → streets → fleet.
    public const string ExampleInstance =
        "6 10 300 3 0 0.5\n" +
        "0 1 2 30 200 M 10\n" +
        "1 3 2 25 150 O 10\n" +
        "1 2 2 35 300 M 20\n" +
        "0 3 1 20 0 C 0\n" +
        "3 5 2 15 100 O 10\n" +
        "2 4 2 30 250 M 30\n" +
        "3 4 2 40 350 O 20\n" +
        "4 5 2 20 0 C 0\n" +
        "5 2 2 45 400 O 30\n" +
        "5 0 2 25 0 C 0\n" +
        "S M L\n";

    public const string ExampleSubmission =
        "3\n" +
        "4\n0 1 3 5 0\n0 1 4\n" +
        "5\n0 1 2 4 5 0\n2\n" +
        "8\n0 1 2 4 5 2 4 5 0\n5 8\n";

    public static Instance ExampleInstanceParsed() =>
        InstanceParser.ParseText(ExampleInstance, "example");

    public static Solution ExampleSolutionParsed() =>
        SolutionReader.ParseText(ExampleSubmission, ExampleInstanceParsed());

    /// <summary>Loads a dataset file by walking up from the test output dir to the repo root.</summary>
    public static Instance LoadDataset(string fileName)
    {
        string dir = AppContext.BaseDirectory;
        for (int up = 0; up < 8 && dir is not null; up++)
        {
            string candidate = Path.Combine(dir, "dataset", fileName);
            if (File.Exists(candidate))
                return InstanceParser.ParseFile(candidate);
            dir = Path.GetDirectoryName(dir)!;
        }
        throw new FileNotFoundException($"Could not locate dataset/{fileName} from {AppContext.BaseDirectory}.");
    }
}
