using System.Data;
using TheBook.Core;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Persists a complete, error-free <see cref="TallyImportPlan"/> into a book in
/// one serializable transaction: every planned account, the Opening voucher
/// (when opening lines exist), and every planned voucher are written together
/// or not at all.
/// </summary>
public static class TallyXmlImporter
{
    public static async Task<TallyImportResult> ImportAsync(
        BookSession session, TallyImportPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(plan);

        if (plan.HasErrors)
        {
            return TallyImportResult.Fail(plan.Errors);
        }

        await using var tx = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        try
        {
            var accountRepository = new AccountRepository(session);
            var accountIdsByCode = new Dictionary<string, Guid>(
                plan.Accounts.Count,
                StringComparer.Ordinal);
            foreach (var planned in plan.Accounts)
            {
                Guid? parentId = null;
                if (!string.IsNullOrEmpty(planned.ParentCode))
                {
                    if (!accountIdsByCode.TryGetValue(planned.ParentCode, out var resolvedParentId))
                    {
                        throw new InvalidOperationException(
                            $"Account '{planned.Code}' references unknown parent code '{planned.ParentCode}'.");
                    }

                    parentId = resolvedParentId;
                }

                var account = new Account(
                    Guid.NewGuid(),
                    parentId,
                    planned.Code,
                    planned.Name,
                    planned.Type,
                    planned.IsGroup,
                    true,
                    null);
                await accountRepository.InsertAsync(account, tx, cancellationToken);
                accountIdsByCode.Add(planned.Code, account.Id);
            }

            var drafts = BuildDrafts(session, plan, accountIdsByCode);
            var post = await new PostingService(session)
                .PostImportedInTransactionAsync(drafts, tx, cancellationToken);
            if (!post.Success)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return TallyImportResult.Fail(post.Errors);
            }

            await tx.CommitAsync(cancellationToken);
            return TallyImportResult.Ok(plan.Accounts.Count, drafts.Count);
        }
        catch
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // The transaction was already completed; nothing to undo.
            }

            throw;
        }
    }

    private static List<VoucherDraft> BuildDrafts(
        BookSession session,
        TallyImportPlan plan,
        IReadOnlyDictionary<string, Guid> accountIdsByCode)
    {
        var drafts = new List<VoucherDraft>(plan.Vouchers.Count + 1);
        if (plan.OpeningLines.Count > 0)
        {
            var openingLines = new List<VoucherLineDraft>(plan.OpeningLines.Count);
            foreach (var line in plan.OpeningLines)
            {
                var amountMinor = line.Side == DebitCredit.Debit
                    ? -line.AmountMinor
                    : line.AmountMinor;
                openingLines.Add(new VoucherLineDraft(
                    ResolveAccount(accountIdsByCode, line.AccountCode),
                    amountMinor,
                    null));
            }

            drafts.Add(new VoucherDraft(
                VoucherType.Opening,
                session.Settings.BooksStartDate.AddDays(-1),
                "Opening balances",
                null,
                openingLines));
        }

        foreach (var voucher in plan.Vouchers)
        {
            var lines = new List<VoucherLineDraft>(voucher.Lines.Count);
            foreach (var line in voucher.Lines)
            {
                lines.Add(new VoucherLineDraft(
                    ResolveAccount(accountIdsByCode, line.AccountCode),
                    line.AmountMinor,
                    null));
            }

            drafts.Add(new VoucherDraft(
                voucher.Type,
                voucher.Date,
                voucher.Narration,
                voucher.Reference,
                lines));
        }

        return drafts;
    }

    private static Guid ResolveAccount(
        IReadOnlyDictionary<string, Guid> accountIdsByCode,
        string code) =>
        accountIdsByCode.TryGetValue(code, out var id)
            ? id
            : throw new InvalidOperationException($"The import plan references unknown account code '{code}'.");
}
