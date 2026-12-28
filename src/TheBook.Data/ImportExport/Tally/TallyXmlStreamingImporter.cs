using System.Globalization;
using Microsoft.Data.Sqlite;
using TheBook.Core;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Streaming Tally XML preview and import. Transactions are parsed once in
/// bounded batches: preview computes the same summary/errors as the in-memory
/// planner without retaining vouchers, and import writes directly into a new,
/// empty book with bulk SQLite settings, prepared statements and batched
/// commits. Cancellation/errors leave the caller-owned new book disposable
/// (the library deletes it on failure).
/// </summary>
public static class TallyXmlStreamingImporter
{
    public const int BatchSize = TallyImportPipeline.DefaultBatchSize;

    /// <summary>
    /// Streams the transactions file to suggest book options and build a review
    /// preview without keeping vouchers in memory.
    /// </summary>
    public static async Task<TallyImportPreview> PreviewSuggestedAsync(
        TallyMasterExport masters,
        string transactionsPath,
        DateOnly? today = null,
        IProgress<TallyImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionsPath);

        var currentDate = today ?? DateOnly.FromDateTime(DateTime.Today);
        var baseOptions = TallyXmlImportPlanner.SuggestOptions(
            masters, new TallyVoucherExport(null, []), currentDate);
        var tentativeOptions = baseOptions with { BooksStartDate = DateOnly.MinValue };
        var state = new TallyXmlImportPlanner.ImportState(
            masters,
            tentativeOptions,
            collectVouchers: false,
            validateBooksStartDate: false);
        var tracker = new TallyImportProgressTracker(progress);

        string? transactionsCompanyName;
        await using (var stream = OpenTransactions(transactionsPath))
        {
            transactionsCompanyName = await TallyImportPipeline.ProcessTransactionsAsync(
                stream,
                BatchSize,
                (batch, _) =>
                {
                    foreach (var voucher in batch)
                    {
                        state.AddVoucher(voucher);
                    }

                    return Task.CompletedTask;
                },
                tracker,
                TallyImportPhase.ScanningTransactions,
                cancellationToken).ConfigureAwait(false);
        }

        var options = baseOptions with
        {
            BooksStartDate = state.SuggestedBooksStartDate(currentDate),
        };
        state.ValidateFinalBooksStartDate(options.BooksStartDate);
        tracker.Complete();
        return new TallyImportPreview(
            options,
            state.ResolveTallyCompanyName(transactionsCompanyName),
            state.BuildSummary(transactionsCompanyName),
            state.BuildErrors());
    }

    /// <summary>
    /// Streams the transactions file using explicit options (for re-validation
    /// after the user edits review options).
    /// </summary>
    public static async Task<TallyImportPreview> PreviewAsync(
        TallyMasterExport masters,
        string transactionsPath,
        TallyImportOptions options,
        IProgress<TallyImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionsPath);
        ArgumentNullException.ThrowIfNull(options);

        var state = new TallyXmlImportPlanner.ImportState(
            masters, options, collectVouchers: false);
        var tracker = new TallyImportProgressTracker(progress);
        string? transactionsCompanyName;
        await using (var stream = OpenTransactions(transactionsPath))
        {
            transactionsCompanyName = await TallyImportPipeline.ProcessTransactionsAsync(
                stream,
                BatchSize,
                (batch, _) =>
                {
                    foreach (var voucher in batch)
                    {
                        state.AddVoucher(voucher);
                    }

                    return Task.CompletedTask;
                },
                tracker,
                TallyImportPhase.ScanningTransactions,
                cancellationToken).ConfigureAwait(false);
        }

        tracker.Complete();
        return new TallyImportPreview(
            options,
            state.ResolveTallyCompanyName(transactionsCompanyName),
            state.BuildSummary(transactionsCompanyName),
            state.BuildErrors());
    }

    /// <summary>
    /// Imports into a newly created empty book session. Accounts and opening
    /// balances are written first, then transactions are streamed in bounded
    /// batches into prepared bulk writers. On failure/cancellation the caller
    /// must dispose and delete the new book file (the library does this).
    /// </summary>
    public static async Task<TallyImportResult> ImportIntoNewBookAsync(
        BookSession session,
        TallyMasterExport masters,
        string transactionsPath,
        TallyImportOptions options,
        IProgress<TallyImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionsPath);
        ArgumentNullException.ThrowIfNull(options);

        if (await CountRowsAsync(session, "accounts", cancellationToken).ConfigureAwait(false) > 0 ||
            await CountRowsAsync(session, "vouchers", cancellationToken).ConfigureAwait(false) > 0)
        {
            return TallyImportResult.Fail(["Streaming import requires a new, empty book."]);
        }

        var state = new TallyXmlImportPlanner.ImportState(
            masters, options, collectVouchers: false);
        if (state.Errors.Count > 0)
        {
            return TallyImportResult.Fail(state.BuildErrors());
        }

        var tracker = new TallyImportProgressTracker(progress);
        tracker.SetPhase(TallyImportPhase.Importing);
        tracker.SetTotalBytes(new FileInfo(transactionsPath).Length);
        tracker.UpdateScan(0, 0, force: true);

        var writer = new TallyBulkBookWriter(session);
        try
        {
            await writer.PrepareAsync(cancellationToken).ConfigureAwait(false);
            var accountsByCode = await writer.InsertAccountsAsync(state.Accounts, cancellationToken)
                .ConfigureAwait(false);
            var accountsById = accountsByCode.Values.ToDictionary(account => account.Id);
            var written = 0;

            if (state.OpeningLines.Count > 0)
            {
                var openingDraft = BuildOpeningDraft(session, state.OpeningLines, accountsByCode);
                var openingValidation = VoucherValidator.Validate(
                    openingDraft, accountsById, session.Settings, isOpening: true);
                if (!openingValidation.IsValid)
                {
                    return TallyImportResult.Fail(
                        openingValidation.Errors.Select(error => $"Opening voucher: {error}").ToList());
                }

                await writer.WriteBatchAsync([openingDraft], cancellationToken).ConfigureAwait(false);
                written++;
                tracker.ReportWritten(written);
            }

            await using (var stream = OpenTransactions(transactionsPath))
            {
                await TallyImportPipeline.ProcessTransactionsAsync(
                    stream,
                    BatchSize,
                    async (batch, token) =>
                    {
                        var drafts = new List<VoucherDraft>(batch.Count);
                        foreach (var record in batch)
                        {
                            token.ThrowIfCancellationRequested();
                            var planned = state.AddVoucher(record);
                            if (state.Errors.Count > 0)
                            {
                                throw new TallyStreamingImportException(state.BuildErrors());
                            }

                            if (planned is null)
                            {
                                continue;
                            }

                            var draft = BuildVoucherDraft(planned, accountsByCode);
                            var validation = VoucherValidator.Validate(
                                draft,
                                accountsById,
                                session.Settings,
                                isOpening: planned.Type == VoucherType.Opening);
                            if (!validation.IsValid)
                            {
                                throw new TallyStreamingImportException(
                                    validation.Errors
                                        .Select(error => $"{planned.Type} voucher {planned.Date:yyyy-MM-dd}: {error}")
                                        .ToList());
                            }

                            drafts.Add(draft);
                        }

                        if (drafts.Count > 0)
                        {
                            await writer.WriteBatchAsync(drafts, token).ConfigureAwait(false);
                            written += drafts.Count;
                            tracker.ReportWritten(written);
                        }
                    },
                    tracker,
                    TallyImportPhase.Importing,
                    cancellationToken).ConfigureAwait(false);
            }

            await writer.CompleteAsync(cancellationToken).ConfigureAwait(false);
            tracker.Complete();
            return TallyImportResult.Ok(state.Accounts.Count, written);
        }
        catch (TallyStreamingImportException exception)
        {
            return TallyImportResult.Fail(exception.Errors);
        }
    }

    private static VoucherDraft BuildOpeningDraft(
        BookSession session,
        IReadOnlyList<TallyPlannedOpeningLine> openingLines,
        IReadOnlyDictionary<string, Account> accountsByCode)
    {
        var lines = new List<VoucherLineDraft>(openingLines.Count);
        foreach (var line in openingLines)
        {
            var amountMinor = line.Side == DebitCredit.Debit
                ? -line.AmountMinor
                : line.AmountMinor;
            lines.Add(new VoucherLineDraft(ResolveAccountId(accountsByCode, line.AccountCode), amountMinor, null));
        }

        return new VoucherDraft(
            VoucherType.Opening,
            session.Settings.BooksStartDate.AddDays(-1),
            "Opening balances",
            null,
            lines);
    }

    private static VoucherDraft BuildVoucherDraft(
        TallyPlannedVoucher voucher,
        IReadOnlyDictionary<string, Account> accountsByCode)
    {
        var lines = new List<VoucherLineDraft>(voucher.Lines.Count);
        foreach (var line in voucher.Lines)
        {
            lines.Add(new VoucherLineDraft(ResolveAccountId(accountsByCode, line.AccountCode), line.AmountMinor, null));
        }

        return new VoucherDraft(
            voucher.Type,
            voucher.Date,
            voucher.Narration,
            voucher.Reference,
            lines);
    }

    private static Guid ResolveAccountId(
        IReadOnlyDictionary<string, Account> accountsByCode,
        string code) =>
        accountsByCode.TryGetValue(code, out var account)
            ? account.Id
            : throw new InvalidOperationException($"The import plan references unknown account code '{code}'.");

    private static FileStream OpenTransactions(string transactionsPath) =>
        new(
            transactionsPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);

    private static async Task<long> CountRowsAsync(
        BookSession session, string table, CancellationToken cancellationToken)
    {
        await using var command = session.Connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table};";
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private sealed class TallyStreamingImportException(IReadOnlyList<string> errors) : Exception
    {
        public IReadOnlyList<string> Errors { get; } = errors;
    }
}
