namespace StreetCleaning.Core.Validation;

public enum ValidationErrorCode
{
    VehicleCountMismatch,
    EmptyRoute,
    DoesNotStartAtDepot,
    DoesNotEndAtDepot,
    NonExistingConnection,
    DirectionViolation,
    TimeLimitExceeded,
    CapacityViolation,
    MandatoryNotCleaned,
    DuplicateCleaning,
    CleanedWithoutTraversal,
    CleanedNonCleanableStreet,
    InvalidStreetId,
    InvalidNodeId,
    NumericalIssue,
    ScoreMismatch,
}

/// <summary>A single validation failure with enough context to locate it.</summary>
public readonly record struct ValidationError(
    ValidationErrorCode Code,
    string Message,
    int VehicleIndex = -1,
    int StreetId = -1,
    int NodeId = -1)
{
    public override string ToString()
    {
        string loc = VehicleIndex >= 0 ? $" [vehicle {VehicleIndex}]" : string.Empty;
        if (StreetId >= 0) loc += $" [street {StreetId}]";
        if (NodeId >= 0) loc += $" [node {NodeId}]";
        return $"{Code}{loc}: {Message}";
    }
}
