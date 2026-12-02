namespace TheBook.Core.Flow;

/// <summary>
/// A step date. V1 supports only a direct binding to a date variable; no formulas or offsets.
/// </summary>
public sealed record FlowDateBinding(string VariableKey);

/// <summary>
/// Which posting account a leg uses: fixed at design time or an account variable at run time.
/// </summary>
public sealed record FlowAccountBinding(Guid? FixedAccountId, string? VariableKey)
{
    public static FlowAccountBinding Fixed(Guid accountId) => new(accountId, null);

    public static FlowAccountBinding Variable(string variableKey) => new(null, variableKey);
}

/// <summary>
/// How much a leg posts: a fixed positive amount in integer minor units, or a money variable.
/// JSON never carries floating-point amounts.
/// </summary>
public sealed record FlowAmountBinding(long? FixedMinorUnits, string? VariableKey)
{
    public static FlowAmountBinding Fixed(long minorUnits) => new(minorUnits, null);

    public static FlowAmountBinding Variable(string variableKey) => new(null, variableKey);
}
