using TheBook.Core;

namespace TheBook.Core.Flow;

/// <summary>
/// Typed run-time inputs for a flow, keyed by variable key. This is what
/// <c>flow_runs.inputs_json</c> stores.
/// </summary>
public sealed record FlowInputs(
    IReadOnlyDictionary<string, Guid> Accounts,
    IReadOnlyDictionary<string, string> Texts,
    IReadOnlyDictionary<string, DateOnly> Dates,
    IReadOnlyDictionary<string, long> MoneyMinor);
