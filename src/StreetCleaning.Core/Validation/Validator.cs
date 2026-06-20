using StreetCleaning.Core.Graph;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Scoring;

namespace StreetCleaning.Core.Validation;

/// <summary>
/// An independent solution validator. It deliberately recomputes everything from the raw
/// routes and the instance (it does not trust the solver's internal bookkeeping), covering
/// all validity conditions plus score, normalizers and numerical-precision checks.
/// </summary>
public sealed class Validator
{
    private readonly Instance _instance;
    private readonly RoadGraph _graph;

    public Validator(Instance instance)
        : this(instance, RoadGraph.Build(instance))
    {
    }

    public Validator(Instance instance, RoadGraph graph)
    {
        _instance = instance;
        _graph = graph;
    }

    public ValidationReport Validate(Solution solution)
    {
        var report = new ValidationReport();
        Instance inst = _instance;

        // (1) Number of vehicles.
        if (solution.Routes.Length != inst.VehicleCount)
            report.Add(new ValidationError(ValidationErrorCode.VehicleCountMismatch,
                $"Expected {inst.VehicleCount} routes, got {solution.Routes.Length}."));

        // Cleaning bookkeeping shared across vehicles.
        var cleanCount = new int[inst.StreetCount];     // how many times each street is declared cleaned
        var routeTimes = new long[solution.Routes.Length];

        for (int r = 0; r < solution.Routes.Length; r++)
        {
            VehicleRoute route = solution.Routes[r];
            var path = route.NodePath;

            // (2) Non-empty route.
            if (path is null || path.Count == 0)
            {
                report.Add(new ValidationError(ValidationErrorCode.EmptyRoute,
                    "Route has no nodes.", r));
                continue;
            }

            // (3) Start / end at depot.
            if (path[0] != inst.Depot)
                report.Add(new ValidationError(ValidationErrorCode.DoesNotStartAtDepot,
                    $"Route starts at {path[0]}, expected depot {inst.Depot}.", r, NodeId: path[0]));
            if (path[^1] != inst.Depot)
                report.Add(new ValidationError(ValidationErrorCode.DoesNotEndAtDepot,
                    $"Route ends at {path[^1]}, expected depot {inst.Depot}.", r, NodeId: path[^1]));

            // (4,5,6) Connectivity, direction and duration along the path.
            long time = 0;
            var traversed = new HashSet<int>();
            for (int i = 0; i < path.Count; i++)
            {
                int node = path[i];
                if ((uint)node >= (uint)inst.NodeCount)
                {
                    report.Add(new ValidationError(ValidationErrorCode.InvalidNodeId,
                        $"Node index {node} out of range.", r, NodeId: node));
                    continue;
                }
                if (i == 0) continue;

                int from = path[i - 1];
                int to = path[i];
                if ((uint)from >= (uint)inst.NodeCount) continue;

                if (!_graph.TryGetStreet(from, to, out int sid, out int dt))
                {
                    // Distinguish a missing connection from a one-way direction violation.
                    bool reverseExists = _graph.TryGetStreet(to, from, out _, out _);
                    report.Add(reverseExists
                        ? new ValidationError(ValidationErrorCode.DirectionViolation,
                            $"Move {from}->{to} violates a one-way direction.", r, NodeId: to)
                        : new ValidationError(ValidationErrorCode.NonExistingConnection,
                            $"No street connects {from}->{to}.", r, NodeId: to));
                    continue;
                }

                time += dt;
                traversed.Add(sid);
            }

            routeTimes[r] = time;
            if (time > inst.TimeLimit)
                report.Add(new ValidationError(ValidationErrorCode.TimeLimitExceeded,
                    $"Route duration {time}s exceeds limit {inst.TimeLimit}s.", r));

            // (7,11,12) Cleaning legality for this vehicle.
            int capacity = route.Type.Capacity();
            foreach (int sid in route.CleanedStreetIds)
            {
                if ((uint)sid >= (uint)inst.StreetCount)
                {
                    report.Add(new ValidationError(ValidationErrorCode.InvalidStreetId,
                        $"Cleaned street id {sid} out of range.", r, sid));
                    continue;
                }

                Street street = inst.Streets[sid];
                if (!street.IsCleanable)
                    report.Add(new ValidationError(ValidationErrorCode.CleanedNonCleanableStreet,
                        $"Connector street {sid} cannot be cleaned.", r, sid));

                if (!route.Type.CanClean(street.Requirement))
                    report.Add(new ValidationError(ValidationErrorCode.CapacityViolation,
                        $"Vehicle {route.Type} (cap {capacity}) cannot clean street {sid} (req {street.Requirement}).", r, sid));

                if (!traversed.Contains(sid))
                    report.Add(new ValidationError(ValidationErrorCode.CleanedWithoutTraversal,
                        $"Street {sid} declared cleaned but never traversed in a valid direction.", r, sid));

                cleanCount[sid]++;
            }
        }

        // (10) Duplicate cleaning.
        for (int sid = 0; sid < cleanCount.Length; sid++)
        {
            if (cleanCount[sid] > 1)
                report.Add(new ValidationError(ValidationErrorCode.DuplicateCleaning,
                    $"Street {sid} is cleaned {cleanCount[sid]} times (must be at most once).", StreetId: sid));
        }

        // (8) Mandatory coverage.
        foreach (int sid in inst.MandatoryStreetIds)
        {
            if (cleanCount[sid] == 0)
                report.Add(new ValidationError(ValidationErrorCode.MandatoryNotCleaned,
                    $"Mandatory street {sid} is not cleaned.", StreetId: sid));
        }

        // (13,14,15,16,17) Score, normalizers, numerical sanity.
        ComputeAndCheckScore(solution, report, routeTimes);

        return report;
    }

    private void ComputeAndCheckScore(Solution solution, ValidationReport report, long[] routeTimes)
    {
        Instance inst = _instance;

        // Independent recomputation of the normalizers.
        double lMax = 0, wMax = 0;
        foreach (var s in inst.Streets)
        {
            if (s.IsCleanable)
            {
                lMax += s.Length;
                wMax += (VehicleType.Large.Capacity() - s.Requirement) * s.LengthKm;
            }
        }
        report.LMax = lMax;
        report.WMax = wMax;
        report.RouteTimes = routeTimes;

        // (14,15) Normalizers must match the instance's precomputed values.
        if (Math.Abs(lMax - inst.LMax) > 1e-6)
            report.Add(new ValidationError(ValidationErrorCode.NumericalIssue,
                $"LMax mismatch: recomputed {lMax} vs instance {inst.LMax}."));
        if (Math.Abs(wMax - inst.WMax) > 1e-6)
            report.Add(new ValidationError(ValidationErrorCode.NumericalIssue,
                $"WMax mismatch: recomputed {wMax} vs instance {inst.WMax}."));

        ScoreBreakdown score = Evaluator.Evaluate(solution);
        report.Score = score;

        // (16) WMax == 0 implies efficiency exactly 1.
        if (wMax == 0 && Math.Abs(score.Efficiency - 1.0) > 1e-12)
            report.Add(new ValidationError(ValidationErrorCode.ScoreMismatch,
                $"WMax is 0 but efficiency is {score.Efficiency} (expected 1)."));

        // (17) Numerical precision / overflow.
        if (!double.IsFinite(score.Score) || !double.IsFinite(score.WaterWaste) || !double.IsFinite(score.CleanedLength))
            report.Add(new ValidationError(ValidationErrorCode.NumericalIssue,
                "Score computation produced a non-finite value."));
        foreach (long t in routeTimes)
        {
            if (t < 0)
                report.Add(new ValidationError(ValidationErrorCode.NumericalIssue,
                    "Negative route time detected (overflow)."));
        }
    }
}
