using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Split;

/// <summary>
/// Evaluates contiguous segments <c>tasks[i..j]</c> of an ordered task list for the
/// Modified Heterogeneous Split. All quantities required by the specification —
/// SegmentTime, SegmentLength, SegmentWaste, SegmentValue and SegmentFeasibility — are
/// answered in O(1) via prefix sums computed once per task list.
/// </summary>
public sealed class SegmentEvaluator
{
    private readonly Instance _instance;
    private readonly int _depot;

    private readonly int[] _entry;
    private readonly int[] _exit;
    private readonly int[] _req;

    // Prefix sums (length n+1).
    private readonly long[] _pStreetTime;   // Σ traversal time
    private readonly long[] _pDead;         // Σ internal deadhead time (dead[p] = exit[p-1]->entry[p])
    private readonly long[] _pBadDead;      // Σ count of unreachable internal deadheads
    private readonly double[] _pLen;        // Σ length (m)
    private readonly double[] _pLenKm;      // Σ length (km)
    private readonly double[] _pReqKm;      // Σ requirement * lengthKm
    private readonly int[] _pCnt20;         // count of req>=20
    private readonly int[] _pCnt30;         // count of req>=30

    private readonly long[] _dDepotEntry;   // dist(depot, entry[i])
    private readonly long[] _dExitDepot;    // dist(exit[i], depot)

    public SegmentEvaluator(Instance instance, IShortestPathService sp, IReadOnlyList<OrientedTask> tasks, TaskCatalog catalog)
    {
        _instance = instance;
        _depot = instance.Depot;
        int n = tasks.Count;
        Count = n;

        _entry = new int[n];
        _exit = new int[n];
        _req = new int[n];
        _dDepotEntry = new long[n];
        _dExitDepot = new long[n];

        _pStreetTime = new long[n + 1];
        _pDead = new long[n + 1];
        _pBadDead = new long[n + 1];
        _pLen = new double[n + 1];
        _pLenKm = new double[n + 1];
        _pReqKm = new double[n + 1];
        _pCnt20 = new int[n + 1];
        _pCnt30 = new int[n + 1];

        for (int k = 0; k < n; k++)
        {
            OrientedTask t = tasks[k];
            int entry = catalog.Entry(t);
            int exit = catalog.Exit(t);
            int req = catalog.Requirement(t);
            int len = catalog.Length(t);
            double lenKm = catalog.LengthKm(t);

            _entry[k] = entry;
            _exit[k] = exit;
            _req[k] = req;
            _dDepotEntry[k] = sp.Distance(_depot, entry);
            _dExitDepot[k] = sp.Distance(exit, _depot);

            long dead = 0;
            int bad = 0;
            if (k > 0)
            {
                dead = sp.Distance(_exit[k - 1], entry);
                if (dead == ShortestPathResult.Unreachable) { bad = 1; dead = 0; }
            }

            _pStreetTime[k + 1] = _pStreetTime[k] + catalog.TraversalTime(t);
            _pDead[k + 1] = _pDead[k] + dead;
            _pBadDead[k + 1] = _pBadDead[k] + bad;
            _pLen[k + 1] = _pLen[k] + len;
            _pLenKm[k + 1] = _pLenKm[k] + lenKm;
            _pReqKm[k + 1] = _pReqKm[k] + req * lenKm;
            _pCnt20[k + 1] = _pCnt20[k] + (req >= 20 ? 1 : 0);
            _pCnt30[k + 1] = _pCnt30[k] + (req >= 30 ? 1 : 0);
        }
    }

    public int Count { get; }

    public const long Infeasible = long.MaxValue;

    /// <summary>True if every node link inside the segment and to/from the depot is reachable.</summary>
    public bool Connected(int i, int j) =>
        _dDepotEntry[i] != ShortestPathResult.Unreachable &&
        _dExitDepot[j] != ShortestPathResult.Unreachable &&
        (_pBadDead[j + 1] - _pBadDead[i + 1]) == 0;

    /// <summary>Total route time for a vehicle serving tasks[i..j] (depot → tasks → depot).</summary>
    public long SegmentTime(int i, int j)
    {
        if (!Connected(i, j)) return Infeasible;
        long internalDead = _pDead[j + 1] - _pDead[i + 1]; // deadheads strictly between tasks i..j
        long streetTime = _pStreetTime[j + 1] - _pStreetTime[i];
        return _dDepotEntry[i] + streetTime + internalDead + _dExitDepot[j];
    }

    /// <summary>Time from the last task's exit back to the depot.</summary>
    public long ReturnTime(int j) => _dExitDepot[j];

    /// <summary>
    /// Route time excluding the final return-to-depot arc. Unlike full SegmentTime this is
    /// monotonically non-decreasing in j, so it is a sound early-termination bound for Split.
    /// </summary>
    public long OpenTime(int i, int j)
    {
        if (!Connected(i, j)) return Infeasible;
        long internalDead = _pDead[j + 1] - _pDead[i + 1];
        long streetTime = _pStreetTime[j + 1] - _pStreetTime[i];
        return _dDepotEntry[i] + streetTime + internalDead;
    }

    public double SegmentLength(int i, int j) => _pLen[j + 1] - _pLen[i];

    /// <summary>Highest cleaning requirement among tasks[i..j] (10/20/30).</summary>
    public int SegmentMaxRequirement(int i, int j)
    {
        if (_pCnt30[j + 1] - _pCnt30[i] > 0) return 30;
        if (_pCnt20[j + 1] - _pCnt20[i] > 0) return 20;
        return 10;
    }

    public double SegmentWaste(int i, int j, VehicleType type)
    {
        double sumLenKm = _pLenKm[j + 1] - _pLenKm[i];
        double sumReqKm = _pReqKm[j + 1] - _pReqKm[i];
        return type.Capacity() * sumLenKm - sumReqKm;
    }

    /// <summary>Objective contribution of cleaning tasks[i..j] with the given vehicle type.</summary>
    public double SegmentValue(int i, int j, VehicleType type)
    {
        double coverage = _instance.LMax > 0 ? SegmentLength(i, j) / _instance.LMax : 0.0;
        double wasteTerm = _instance.WMax > 0 ? SegmentWaste(i, j, type) / _instance.WMax : 0.0;
        return _instance.Alpha * coverage - (1.0 - _instance.Alpha) * wasteTerm;
    }

    /// <summary>A segment is feasible if the vehicle can clean every task and the time fits T.</summary>
    public bool SegmentFeasible(int i, int j, VehicleType type)
    {
        if (!type.CanClean(SegmentMaxRequirement(i, j))) return false;
        long time = SegmentTime(i, j);
        return time != Infeasible && time <= _instance.TimeLimit;
    }
}
