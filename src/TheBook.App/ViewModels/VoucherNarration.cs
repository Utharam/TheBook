using TheBook.Core;
using TheBook.Reports;

namespace TheBook_App.ViewModels;

/// <summary>
/// A readable narration for Tally-imported vouchers whose narration is blank:
/// falls back to the debit-side (or credit-side) account names, Tally
/// "Particulars" style, so rows stay distinguishable.
/// </summary>
public static class VoucherNarration
{
    public static string For(DaybookEntry entry, IReadOnlyDictionary<Guid, Account> accounts)
    {
        if (!string.IsNullOrWhiteSpace(entry.Narration))
        {
            return entry.Narration.Trim();
        }

        var debitNames = entry.Lines
            .Where(line => line.AmountMinor < 0)
            .Select(line => Name(line.AccountId, accounts))
            .Where(name => name is not null)
            .Select(name => name!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2)
            .ToList();
        if (debitNames.Count > 0)
        {
            return string.Join(" / ", debitNames);
        }

        var creditNames = entry.Lines
            .Where(line => line.AmountMinor > 0)
            .Select(line => Name(line.AccountId, accounts))
            .Where(name => name is not null)
            .Select(name => name!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2)
            .ToList();
        return creditNames.Count > 0
            ? string.Join(" / ", creditNames)
            : "(no narration)";
    }

    private static string? Name(Guid accountId, IReadOnlyDictionary<Guid, Account> accounts) =>
        accounts.TryGetValue(accountId, out var account) ? account.Name : null;
}
