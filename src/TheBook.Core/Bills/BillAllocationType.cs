namespace TheBook.Core.Bills;

/// <summary>
/// Bill allocation kind persisted using the stable PascalCase codes exposed by
/// <see cref="BillAllocationTypeCodes"/> (matching the SQLite CHECK constraint).
/// Never rename an existing code; only add new values.
/// </summary>
public enum BillAllocationType
{
    NewRef,
    AgainstRef,
    OnAccount
}

/// <summary>
/// Stable persisted codes and display labels for <see cref="BillAllocationType"/>.
/// </summary>
public static class BillAllocationTypeCodes
{
    /// <summary>Returns the stable persisted code for an allocation type (for example <c>NewRef</c>).</summary>
    public static string Code(BillAllocationType type) => type switch
    {
        BillAllocationType.NewRef => "NewRef",
        BillAllocationType.AgainstRef => "AgainstRef",
        BillAllocationType.OnAccount => "OnAccount",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown bill allocation type.")
    };

    /// <summary>Returns the human-readable label for an allocation type.</summary>
    public static string DisplayLabel(BillAllocationType type) => type switch
    {
        BillAllocationType.NewRef => "New Ref",
        BillAllocationType.AgainstRef => "Against Ref",
        BillAllocationType.OnAccount => "On Account",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown bill allocation type.")
    };

    /// <summary>
    /// Parses a persisted code. Matching is exact and case-sensitive; unknown codes return <see langword="false"/>.
    /// </summary>
    public static bool TryParseCode(string? code, out BillAllocationType type)
    {
        switch (code)
        {
            case "NewRef":
                type = BillAllocationType.NewRef;
                return true;
            case "AgainstRef":
                type = BillAllocationType.AgainstRef;
                return true;
            case "OnAccount":
                type = BillAllocationType.OnAccount;
                return true;
            default:
                type = default;
                return false;
        }
    }

    /// <summary>Parses a persisted code, throwing <see cref="FormatException"/> for unknown codes.</summary>
    public static BillAllocationType ParseCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return TryParseCode(code, out var type)
            ? type
            : throw new FormatException($"Unknown bill allocation type code '{code}'.");
    }
}
