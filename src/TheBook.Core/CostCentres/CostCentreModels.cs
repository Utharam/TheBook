namespace TheBook.Core.CostCentres;

/// <summary>
/// A cost category used to group cost centres (for example "Primary Cost Category",
/// "Departments", or "Projects").
/// </summary>
public sealed record CostCategoryInfo(
    Guid Id,
    string Name,
    bool IsActive = true,
    int SortOrder = 0);

/// <summary>
/// Lightweight reference to a cost centre used by allocation validation.
/// </summary>
public sealed record CostCentreRef(
    Guid Id,
    bool IsActive,
    bool IsGroup,
    string? Name = null);

/// <summary>
/// Full cost centre metadata used for hierarchy rollups and reporting.
/// </summary>
public sealed record CostCentreInfo(
    Guid Id,
    Guid CategoryId,
    Guid? ParentId,
    string Name,
    string? Code = null,
    bool IsGroup = false,
    bool IsActive = true,
    int SortOrder = 0,
    string? Description = null);

/// <summary>
/// A single signed cost-centre split attached to a voucher line.
/// Negative amounts are debits; positive amounts are credits (matching <see cref="BalanceSide"/>).
/// </summary>
public sealed record CostCentreAllocationInput(
    Guid CostCentreId,
    long AmountMinor);
