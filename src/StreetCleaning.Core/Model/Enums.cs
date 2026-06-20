namespace StreetCleaning.Core.Model;

/// <summary>
/// Vehicle type. The enum value is the water capacity in liters per kilometer,
/// which equals the amount of water spent per km when cleaning.
/// </summary>
public enum VehicleType
{
    Small = 10,
    Medium = 20,
    Large = 30,
}

/// <summary>Street category.</summary>
public enum StreetCategory
{
    /// <summary>Must be cleaned for a valid solution.</summary>
    Mandatory,

    /// <summary>May be cleaned for additional score.</summary>
    Optional,

    /// <summary>Movement only; never cleaned, contributes no score.</summary>
    Connector,
}

public static class VehicleTypeExtensions
{
    /// <summary>Water capacity (liters/km) of the vehicle type.</summary>
    public static int Capacity(this VehicleType type) => (int)type;

    /// <summary>Parses a single fleet token: S, M or L.</summary>
    public static VehicleType Parse(char token) => token switch
    {
        'S' or 's' => VehicleType.Small,
        'M' or 'm' => VehicleType.Medium,
        'L' or 'l' => VehicleType.Large,
        _ => throw new FormatException($"Unknown vehicle type token '{token}'. Expected S, M or L."),
    };

    /// <summary>Single-character code (S/M/L) used in input/output files.</summary>
    public static char Code(this VehicleType type) => type switch
    {
        VehicleType.Small => 'S',
        VehicleType.Medium => 'M',
        VehicleType.Large => 'L',
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    /// <summary>True if a vehicle of this type can clean a street with the given requirement.</summary>
    public static bool CanClean(this VehicleType type, int requirement) => (int)type >= requirement;
}

public static class StreetCategoryExtensions
{
    public static StreetCategory Parse(string token) => token switch
    {
        "M" => StreetCategory.Mandatory,
        "O" => StreetCategory.Optional,
        "C" => StreetCategory.Connector,
        _ => throw new FormatException($"Unknown street category '{token}'. Expected M, O or C."),
    };

    public static bool IsCleanable(this StreetCategory category) =>
        category is StreetCategory.Mandatory or StreetCategory.Optional;
}
