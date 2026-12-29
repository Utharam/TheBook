using System.Data;
using System.Globalization;
using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Core.Bills;
using TheBook.Core.CostCentres;
using TheBook.Core.Flow;
using TheBook.Data.Audit;

namespace TheBook.Data;

public sealed record PostResult(bool Success, Voucher? Voucher, IReadOnlyList<string> Errors);

public sealed record FlowPostResult(bool Success, IReadOnlyList<Voucher> Vouchers, IReadOnlyList<string> Errors);

public sealed record ImportPostResult(bool Success, IReadOnlyList<Voucher> Vouchers, IReadOnlyList<string> Errors);

/// <summary>
/// The first write path into the ledger. Every voucher is inserted inside a single
/// BEGIN IMMEDIATE transaction: validate, allocate the number, insert, commit.
/// </summary>
public sealed class PostingService(BookSession session)
{
    public async Task<PostResult> PostManualAsync(VoucherDraft draft, CancellationToken ct = default)
    {
        if (draft is null)
        {
            return Fail("A voucher draft is required.");
        }

        if (draft.Type == VoucherType.Opening)
        {
            return Fail("Manual posting cannot create an opening voucher. Use the opening balance flow.");
        }

        await using var tx = BeginImmediate();
        try
        {
            var accounts = await LoadAccountsAsync(tx, ct);
            var features = await LoadFeaturesAsync(tx, ct);
            var costCentres = await LoadCostCentresAsync(tx, ct);
            var bills = await LoadBillsAsync(tx, ct);
            var validation = VoucherValidator.Validate(
                draft, accounts, session.Settings, isOpening: false,
                features: features, costCentres: costCentres, billRefs: bills.Refs);
            if (!validation.IsValid)
            {
                await RollbackAsync(tx);
                return new PostResult(false, null, validation.Errors);
            }

            var duplicateErrors = FindNewBillNumberConflicts([draft], accounts);
            if (duplicateErrors.Count > 0)
            {
                await RollbackAsync(tx);
                return new PostResult(false, null, duplicateErrors);
            }

            var voucher = await InsertVoucherAsync(
                draft, isOpening: false, tx, ct, bills: bills.Bills);
            await tx.CommitAsync(ct);
            return new PostResult(true, voucher, []);
        }
        catch (SqliteException ex)
        {
            await RollbackAsync(tx);
            return Fail(DatabaseError("posting", ex));
        }
    }

    public async Task<FlowPostResult> PostFlowAsync(
        FlowTemplate template,
        FlowInputs inputs,
        CancellationToken ct = default)
    {
        if (template is null)
        {
            return FailFlow("A flow template is required.");
        }

        if (inputs is null)
        {
            return FailFlow("Flow inputs are required.");
        }

        if (!template.IsActive)
        {
            return FailFlow("The flow template is inactive.");
        }

        var storedTemplate = await new FlowTemplateRepository(session).GetAsync(template.Id, ct);
        if (storedTemplate is null)
        {
            return FailFlow("The flow template must be saved before it can be posted.");
        }

        // Validate and resolve once outside the transaction so invalid input never
        // opens a write transaction.
        var accounts = await LoadAccountsAsync(null, ct);
        var features = await LoadFeaturesAsync(null, ct);
        var costCentres = await LoadCostCentresAsync(null, ct);
        var bills = await LoadBillsAsync(null, ct);
        var check = CheckFlow(template, inputs, accounts, features, costCentres, bills.Refs);
        if (check.Errors.Count > 0)
        {
            return FailFlow(check.Errors);
        }

        await using var tx = BeginImmediate();
        try
        {
            // Re-read and re-validate inside the write transaction so account or
            // feature changes cannot slip in between the check above and the inserts below.
            var transactionAccounts = await LoadAccountsAsync(tx, ct);
            var transactionFeatures = await LoadFeaturesAsync(tx, ct);
            var transactionCostCentres = await LoadCostCentresAsync(tx, ct);
            var transactionBills = await LoadBillsAsync(tx, ct);
            check = CheckFlow(
                template, inputs, transactionAccounts, transactionFeatures,
                transactionCostCentres, transactionBills.Refs);
            if (check.Errors.Count > 0)
            {
                await RollbackAsync(tx);
                return FailFlow(check.Errors);
            }

            var duplicateErrors = FindNewBillNumberConflicts(check.Drafts, transactionAccounts);
            if (duplicateErrors.Count > 0)
            {
                await RollbackAsync(tx);
                return FailFlow(duplicateErrors);
            }

            var run = new FlowRun(
                Guid.NewGuid(),
                template.Id,
                FlowTemplateSerializer.Serialize(template),
                FlowInputsSerializer.Serialize(inputs),
                DateTimeOffset.UtcNow);
            await new FlowRunRepository(session).InsertAsync(run, tx, ct);

            var vouchers = new List<Voucher>(check.Drafts.Count);
            foreach (var draft in check.Drafts)
            {
                vouchers.Add(await InsertVoucherAsync(
                    draft,
                    isOpening: false,
                    tx,
                    ct,
                    flowRunId: run.Id,
                    bills: transactionBills.Bills));
            }

            await new AuditEventRepository(session).AppendAsync(
                AuditEventTypes.FlowPosted,
                AuditEntityTypes.FlowRun,
                Key(run.Id),
                $"Posted flow '{template.Name}' with {vouchers.Count} voucher(s)",
                JsonSerializer.Serialize(new
                {
                    flowRunId = Key(run.Id),
                    templateId = Key(template.Id),
                    templateName = template.Name,
                    voucherCount = vouchers.Count,
                    voucherIds = vouchers.Select(voucher => Key(voucher.Id)).ToList(),
                    voucherNumbers = vouchers.Select(voucher => voucher.Number).ToList(),
                }),
                tx,
                ct);

            await tx.CommitAsync(ct);
            return new FlowPostResult(true, vouchers, []);
        }
        catch (SqliteException ex)
        {
            await RollbackAsync(tx);
            return FailFlow(DatabaseError("posting the flow", ex));
        }
        catch
        {
            await RollbackAsync(tx);
            throw;
        }
    }

    /// <summary>
    /// Validates and inserts a batch of imported vouchers inside the caller's
    /// transaction. The caller owns commit/rollback, so nothing is written when
    /// validation fails and no transaction state is changed on return.
    /// </summary>
    public async Task<ImportPostResult> PostImportedInTransactionAsync(
        IReadOnlyList<VoucherDraft> drafts, SqliteTransaction tx, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        ArgumentNullException.ThrowIfNull(tx);

        var accounts = await LoadAccountsAsync(tx, ct);
        var features = await LoadFeaturesAsync(tx, ct);
        var costCentres = await LoadCostCentresAsync(tx, ct);
        var bills = await LoadBillsAsync(tx, ct);
        var errors = new List<string>();
        var openingIndex = -1;
        for (var i = 0; i < drafts.Count; i++)
        {
            var draft = drafts[i];
            if (draft is null)
            {
                errors.Add($"Voucher {i + 1}: a voucher draft is required.");
                continue;
            }

            if (draft.Type != VoucherType.Opening)
            {
                continue;
            }

            if (openingIndex >= 0)
            {
                errors.Add($"Voucher {i + 1}: only one opening voucher can be imported at a time.");
                continue;
            }

            openingIndex = i;
        }

        if (openingIndex >= 0)
        {
            var existingOpening = await session.Connection.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM vouchers WHERE type = 'Opening' AND is_reversed = 0 AND is_reversal = 0;",
                    transaction: tx,
                    cancellationToken: ct));
            if (existingOpening > 0)
            {
                errors.Add(
                    $"Voucher {openingIndex + 1}: an opening voucher already exists. " +
                    "Reverse it before posting a new one.");
            }
        }

        for (var i = 0; i < drafts.Count; i++)
        {
            var draft = drafts[i];
            if (draft is null)
            {
                continue;
            }

            var validation = VoucherValidator.Validate(
                draft,
                accounts,
                session.Settings,
                isOpening: draft.Type == VoucherType.Opening,
                features: features,
                costCentres: costCentres,
                billRefs: bills.Refs);
            if (!validation.IsValid)
            {
                errors.AddRange(validation.Errors.Select(error => $"Voucher {i + 1}: {error}"));
            }
        }

        if (errors.Count == 0)
        {
            errors.AddRange(FindNewBillNumberConflicts(drafts, accounts));
        }

        if (errors.Count > 0)
        {
            return new ImportPostResult(false, [], errors);
        }

        var vouchers = new List<Voucher>(drafts.Count);
        foreach (var draft in drafts)
        {
            var isOpening = draft.Type == VoucherType.Opening;
            vouchers.Add(await InsertVoucherAsync(
                draft, isOpening, tx, ct, bills: bills.Bills));
        }

        return new ImportPostResult(true, vouchers, []);
    }

    public async Task<PostResult> PostOpeningAsync(VoucherDraft draft, CancellationToken ct = default)
    {
        if (draft is null)
        {
            return Fail("A voucher draft is required.");
        }

        if (draft.Type != VoucherType.Opening)
        {
            return Fail("An opening voucher must have the Opening type.");
        }

        var openingDate = session.Settings.BooksStartDate.AddDays(-1);
        if (draft.Date != openingDate)
        {
            return Fail(
                $"An opening voucher must be dated {openingDate:yyyy-MM-dd}, one day before the books start date.");
        }

        await using var tx = BeginImmediate();
        try
        {
            var accounts = await LoadAccountsAsync(tx, ct);
            var features = await LoadFeaturesAsync(tx, ct);
            var costCentres = await LoadCostCentresAsync(tx, ct);
            var bills = await LoadBillsAsync(tx, ct);
            var validation = VoucherValidator.Validate(
                draft, accounts, session.Settings, isOpening: true,
                features: features, costCentres: costCentres, billRefs: bills.Refs);
            if (!validation.IsValid)
            {
                await RollbackAsync(tx);
                return new PostResult(false, null, validation.Errors);
            }

            var duplicateErrors = FindNewBillNumberConflicts([draft], accounts);
            if (duplicateErrors.Count > 0)
            {
                await RollbackAsync(tx);
                return new PostResult(false, null, duplicateErrors);
            }

            var existingOpening = await session.Connection.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM vouchers WHERE type = 'Opening' AND is_reversed = 0 AND is_reversal = 0;",
                    transaction: tx,
                    cancellationToken: ct));
            if (existingOpening > 0)
            {
                await RollbackAsync(tx);
                return Fail("An opening voucher already exists. Reverse it before posting a new one.");
            }

            var voucher = await InsertVoucherAsync(
                draft, isOpening: true, tx, ct, bills: bills.Bills);
            await tx.CommitAsync(ct);
            return new PostResult(true, voucher, []);
        }
        catch (SqliteException ex)
        {
            await RollbackAsync(tx);
            return Fail(DatabaseError("posting the opening voucher", ex));
        }
    }

    public async Task<PostResult> ReverseAsync(
        Guid voucherId,
        DateOnly reversalDate,
        string? narration,
        CancellationToken ct = default)
    {
        if (reversalDate < session.Settings.BooksStartDate)
        {
            return Fail(
                $"A reversal must be dated on or after the books start date {session.Settings.BooksStartDate:yyyy-MM-dd}.");
        }

        await using var tx = BeginImmediate();
        try
        {
            var repository = new VoucherRepository(session);
            var original = await repository.GetAsync(voucherId, tx);
            if (original is null)
            {
                await RollbackAsync(tx);
                return Fail("The voucher to reverse was not found.");
            }

            if (original.IsReversal)
            {
                await RollbackAsync(tx);
                return Fail("A reversal voucher cannot itself be reversed.");
            }

            if (original.IsReversed)
            {
                await RollbackAsync(tx);
                return Fail("The voucher has already been reversed.");
            }

            var existingReversal = await session.Connection.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM vouchers WHERE reversal_of_id = @id;",
                    new { id = voucherId.ToString("N", CultureInfo.InvariantCulture) },
                    tx,
                    cancellationToken: ct));
            if (existingReversal > 0)
            {
                await RollbackAsync(tx);
                return Fail("The voucher already has a reversal.");
            }

            var billConflicts = await FindBillReversalConflictsAsync(original, tx, ct);
            if (billConflicts.Count > 0)
            {
                await RollbackAsync(tx);
                return new PostResult(false, null, billConflicts);
            }

            const string prefix = "REV";
            var fiscalYear = FiscalYear.Label(reversalDate, session.Settings.FiscalYearStartMonth);
            var sequence = await new SequenceRepository(session).NextAsync(tx, prefix, fiscalYear, ct);

            if (original.Lines.Any(line =>
                    line.AmountMinor == long.MinValue
                    || line.FxAmountMinor is long fxAmount && fxAmount == long.MinValue
                    || line.CostAllocations?.Any(allocation => allocation.AmountMinor == long.MinValue) == true
                    || line.BillAllocations?.Any(allocation => allocation.AmountMinor == long.MinValue) == true))
            {
                await RollbackAsync(tx);
                return Fail("Cannot reverse a line with the minimum representable amount.");
            }

            var reversalId = Guid.NewGuid();
            var lines = original.Lines
                .Select(line => new VoucherLine(
                    Guid.NewGuid(),
                    reversalId,
                    line.AccountId,
                    checked(-line.AmountMinor),
                    line.Memo,
                    line.SortOrder,
                    line.CurrencyCode,
                    line.FxRate,
                    line.FxAmountMinor is { } fxAmountMinor ? checked(-fxAmountMinor) : null,
                    line.FxScale,
                    line.CostAllocations is { Count: > 0 }
                        ? line.CostAllocations
                            .Select(allocation => new VoucherLineCostAllocation(
                                Guid.NewGuid(),
                                allocation.CostCentreId,
                                checked(-allocation.AmountMinor),
                                allocation.SortOrder))
                            .ToList()
                        : null,
                    line.BillAllocations is { Count: > 0 }
                        ? line.BillAllocations
                            .Select(allocation => new VoucherLineBillAllocation(
                                Guid.NewGuid(),
                                allocation.Type,
                                checked(-allocation.AmountMinor),
                                allocation.BillId,
                                allocation.BillNumber,
                                allocation.BillDate,
                                allocation.DueDate,
                                allocation.SortOrder))
                            .ToList()
                        : null))
                .ToList();

            var reversal = new Voucher(
                reversalId,
                original.Type,
                VoucherNumbering.Format(prefix, fiscalYear, sequence),
                reversalDate,
                narration,
                original.Reference,
                null,
                voucherId,
                true,
                false,
                lines);

            // Flag the original before inserting the reversal so the final state is
            // internally consistent at every point in the transaction. The opening index
            // excludes both is_reversed originals and is_reversal rows, so the order is
            // not required for uniqueness; both writes still share this transaction and
            // roll back together.
            await repository.SetReversedAsync(voucherId, tx);
            await repository.InsertAsync(reversal, tx);
            await new AuditEventRepository(session).AppendAsync(
                AuditEventTypes.VoucherReversed,
                AuditEntityTypes.Voucher,
                Key(voucherId),
                $"Reversed {original.Number} with {reversal.Number}",
                JsonSerializer.Serialize(new
                {
                    originalId = Key(voucherId),
                    originalNumber = original.Number,
                    originalType = original.Type.ToString(),
                    reversalId = Key(reversalId),
                    reversalNumber = reversal.Number,
                    date = reversalDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    narration,
                }),
                tx,
                ct);
            await tx.CommitAsync(ct);
            return new PostResult(true, reversal, []);
        }
        catch (SqliteException ex)
        {
            await RollbackAsync(tx);
            return Fail(DatabaseError("reversing", ex));
        }
    }

    private SqliteTransaction BeginImmediate() =>
        session.Connection.BeginTransaction(IsolationLevel.Serializable, deferred: false);

    private async Task<IReadOnlyDictionary<Guid, Account>> LoadAccountsAsync(
        SqliteTransaction? tx,
        CancellationToken ct) =>
        (await new AccountRepository(session).GetAllAsync(tx, ct)).ToDictionary(a => a.Id);

    private async Task<BookFeatures> LoadFeaturesAsync(
        SqliteTransaction? tx,
        CancellationToken ct) =>
        await new BookFeaturesRepository(session).GetAsync(tx, ct);

    private async Task<IReadOnlyDictionary<Guid, CostCentreRef>> LoadCostCentresAsync(
        SqliteTransaction? tx,
        CancellationToken ct) =>
        await new CostCentreRepository(session).GetRefsAsync(tx, ct);

    private async Task<(IReadOnlyDictionary<Guid, BillRef> Refs, IReadOnlyDictionary<Guid, BillInfo> Bills)>
        LoadBillsAsync(SqliteTransaction? tx, CancellationToken ct)
    {
        var summaries = await new BillRepository(session).GetBillsAsync(
            accountId: null, includeSettled: true, asOf: null, tx: tx, ct: ct);
        var infos = summaries.ToDictionary(
            bill => bill.Id,
            bill => new BillInfo(
                bill.Id,
                bill.AccountId,
                bill.BillNumber,
                bill.BillDate,
                bill.DueDate,
                bill.OriginalAmountMinor));
        var refs = summaries.ToDictionary(
            bill => bill.Id,
            bill => new BillRef(
                bill.Id,
                bill.AccountId,
                bill.BillNumber,
                bill.OpenBalanceMinor));
        return (refs, infos);
    }

    private static List<string> FindNewBillNumberConflicts(
        IReadOnlyList<VoucherDraft> drafts,
        IReadOnlyDictionary<Guid, Account> accounts)
    {
        var errors = new List<string>();
        var usedInBatch = new Dictionary<Guid, HashSet<string>>();

        foreach (var draft in drafts)
        {
            foreach (var line in draft.Lines)
            {
                if (line.BillAllocations is not { Count: > 0 } allocations)
                {
                    continue;
                }

                // Duplicates within one line are already reported by the pure
                // validator; this catches duplicates across lines and vouchers.
                var lineNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var allocation in allocations)
                {
                    if (allocation.Type != BillAllocationType.NewRef
                        || string.IsNullOrWhiteSpace(allocation.NewBillNumber))
                    {
                        continue;
                    }

                    var number = allocation.NewBillNumber.Trim();
                    if (!lineNumbers.Add(number))
                    {
                        continue;
                    }

                    if (!usedInBatch.TryGetValue(line.AccountId, out var used))
                    {
                        used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        usedInBatch[line.AccountId] = used;
                    }

                    if (!used.Add(number))
                    {
                        var accountLabel = accounts.TryGetValue(line.AccountId, out var account)
                            ? $"'{account.Code} {account.Name}'"
                            : $"'{line.AccountId}'";
                        errors.Add(
                            $"Bill number '{number}' is used more than once for account {accountLabel} in this posting.");
                    }
                }
            }
        }

        return errors;
    }

    private async Task<List<string>> FindBillReversalConflictsAsync(
        Voucher original,
        SqliteTransaction tx,
        CancellationToken ct)
    {
        var errors = new List<string>();
        foreach (var line in original.Lines)
        {
            if (line.BillAllocations is not { Count: > 0 } allocations)
            {
                continue;
            }

            foreach (var allocation in allocations)
            {
                if (allocation.Type != BillAllocationType.NewRef
                    || allocation.BillId is not Guid billId
                    || billId == Guid.Empty)
                {
                    continue;
                }

                var settlingNumbers = (await session.Connection.QueryAsync<string>(
                    new CommandDefinition(
                        """
                        SELECT v.number
                        FROM vouchers v
                        WHERE v.id IN (
                                SELECT vl.voucher_id
                                FROM bill_allocations ba
                                INNER JOIN voucher_lines vl ON vl.id = ba.voucher_line_id
                                WHERE ba.bill_id = @billId
                                  AND ba.allocation_type = 'AgainstRef')
                          AND v.id <> @originalId
                          AND v.is_reversed = 0
                          AND v.is_reversal = 0
                        ORDER BY v.date, v.number;
                        """,
                        new
                        {
                            billId = Key(billId),
                            originalId = Key(original.Id),
                        },
                        tx,
                        cancellationToken: ct))).ToList();
                if (settlingNumbers.Count == 0)
                {
                    continue;
                }

                var billNumber = !string.IsNullOrWhiteSpace(allocation.BillNumber)
                    ? allocation.BillNumber!
                    : billId.ToString("N", CultureInfo.InvariantCulture);
                errors.Add(
                    $"Cannot reverse {original.Number}: bill {billNumber} is settled by voucher(s) " +
                    $"{string.Join(", ", settlingNumbers)}. Reverse those settlements first.");
            }
        }

        return errors;
    }

    private FlowCheck CheckFlow(
        FlowTemplate template,
        FlowInputs inputs,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookFeatures features,
        IReadOnlyDictionary<Guid, CostCentreRef> costCentres,
        IReadOnlyDictionary<Guid, BillRef> billRefs)
    {
        if (template.Steps?.Any(step => step.Type == VoucherType.Opening) == true)
        {
            return new FlowCheck(
                [],
                ["Flow steps cannot post Opening vouchers; use the opening balance flow."]);
        }

        var validation = FlowTemplateValidator.Validate(template, accounts, session.Settings);
        if (validation.Errors.Count > 0)
        {
            return new FlowCheck([], validation.Errors);
        }

        var resolution = FlowResolver.Resolve(template, inputs, accounts, session.Settings);
        if (resolution.Errors.Count > 0)
        {
            return new FlowCheck([], resolution.Errors);
        }

        var featureErrors = new List<string>();
        foreach (var draft in resolution.Vouchers)
        {
            var draftValidation = VoucherValidator.Validate(
                draft, accounts, session.Settings, isOpening: false,
                features: features, costCentres: costCentres, billRefs: billRefs);
            if (!draftValidation.IsValid)
            {
                featureErrors.AddRange(draftValidation.Errors);
            }
        }

        return featureErrors.Count > 0
            ? new FlowCheck([], featureErrors)
            : new FlowCheck(resolution.Vouchers, []);
    }

    private async Task<Voucher> InsertVoucherAsync(
        VoucherDraft draft,
        bool isOpening,
        SqliteTransaction tx,
        CancellationToken ct,
        Guid? flowRunId = null,
        IReadOnlyDictionary<Guid, BillInfo>? bills = null)
    {
        var type = isOpening ? VoucherType.Opening : draft.Type;
        var prefix = VoucherNumbering.PrefixFor(type, isReversal: false);
        var fiscalYear = FiscalYear.Label(draft.Date, session.Settings.FiscalYearStartMonth);
        var sequence = await new SequenceRepository(session).NextAsync(tx, prefix, fiscalYear, ct);

        var voucherId = Guid.NewGuid();
        var lines = draft.Lines
            .Select((line, index) =>
            {
                IReadOnlyList<VoucherLineBillAllocation>? billAllocations = null;
                if (line.BillAllocations is { Count: > 0 } proposed)
                {
                    var mapped = new List<VoucherLineBillAllocation>(proposed.Count);
                    for (var allocationIndex = 0; allocationIndex < proposed.Count; allocationIndex++)
                    {
                        var allocation = proposed[allocationIndex];
                        Guid? billId = allocation.Type switch
                        {
                            BillAllocationType.NewRef => Guid.NewGuid(),
                            BillAllocationType.AgainstRef => allocation.BillId,
                            _ => null,
                        };
                        string? billNumber = null;
                        DateOnly? billDate = null;
                        DateOnly? dueDate = null;
                        if (allocation.Type == BillAllocationType.NewRef)
                        {
                            billNumber = allocation.NewBillNumber?.Trim();
                            billDate = allocation.NewBillDate ?? draft.Date;
                            dueDate = allocation.NewDueDate;
                        }
                        else if (allocation.Type == BillAllocationType.AgainstRef
                                 && allocation.BillId is Guid referenceId
                                 && bills is not null
                                 && bills.TryGetValue(referenceId, out var referencedBill))
                        {
                            billNumber = referencedBill.BillNumber;
                            billDate = referencedBill.BillDate;
                            dueDate = referencedBill.DueDate;
                        }

                        mapped.Add(new VoucherLineBillAllocation(
                            Guid.NewGuid(),
                            allocation.Type,
                            allocation.AmountMinor,
                            billId,
                            billNumber,
                            billDate,
                            dueDate,
                            allocationIndex));
                    }

                    billAllocations = mapped;
                }

                return new VoucherLine(
                    Guid.NewGuid(),
                    voucherId,
                    line.AccountId,
                    line.AmountMinor,
                    line.Memo,
                    index,
                    line.CurrencyCode,
                    line.FxRate,
                    line.FxAmountMinor,
                    line.FxScale,
                    line.CostAllocations is { Count: > 0 }
                        ? line.CostAllocations
                            .Select((allocation, allocationIndex) => new VoucherLineCostAllocation(
                                Guid.NewGuid(),
                                allocation.CostCentreId,
                                allocation.AmountMinor,
                                allocationIndex))
                            .ToList()
                        : null,
                    billAllocations);
            })
            .ToList();

        var voucher = new Voucher(
            voucherId,
            type,
            VoucherNumbering.Format(prefix, fiscalYear, sequence),
            draft.Date,
            draft.Narration,
            draft.Reference,
            flowRunId,
            null,
            false,
            false,
            lines);

        await new VoucherRepository(session).InsertAsync(voucher, tx);
        await new AuditEventRepository(session).AppendAsync(
            isOpening ? AuditEventTypes.OpeningPosted : AuditEventTypes.VoucherPosted,
            AuditEntityTypes.Voucher,
            Key(voucher.Id),
            isOpening
                ? $"Posted opening voucher {voucher.Number}"
                : $"Posted {voucher.Type} voucher {voucher.Number}",
            JsonSerializer.Serialize(new
            {
                voucherId = Key(voucher.Id),
                voucherNumber = voucher.Number,
                voucherType = voucher.Type.ToString(),
                date = voucher.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                flowRunId = voucher.FlowRunId?.ToString("N", CultureInfo.InvariantCulture),
                reversalOfId = voucher.ReversalOfId?.ToString("N", CultureInfo.InvariantCulture),
                lineCount = voucher.Lines.Count,
            }),
            tx,
            ct);
        return voucher;
    }

    private static string Key(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    private sealed record FlowCheck(IReadOnlyList<VoucherDraft> Drafts, IReadOnlyList<string> Errors);

    private static FlowPostResult FailFlow(string error) => new(false, [], [error]);

    private static FlowPostResult FailFlow(IReadOnlyList<string> errors) => new(false, [], errors);

    private static PostResult Fail(string error) => new(false, null, [error]);

    private static async Task RollbackAsync(SqliteTransaction tx)
    {
        try
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            // The transaction was already completed; there is nothing left to undo.
        }
    }

    private static string DatabaseError(string action, SqliteException ex)
    {
        var message = ex.Message;
        if (message.Contains("ux_vouchers_opening", StringComparison.Ordinal))
        {
            return "An opening voucher already exists. Reverse it before posting a new one.";
        }

        if (message.Contains("ux_vouchers_reversal", StringComparison.Ordinal))
        {
            return "The voucher already has a reversal.";
        }

        if (message.Contains("ux_bills_account_number", StringComparison.Ordinal)
            || message.Contains("bills.account_id", StringComparison.Ordinal))
        {
            return "A bill with the same number already exists for this account. " +
                   "Bill numbers must be unique per account (case-insensitive).";
        }

        return $"A database error prevented {action}: {message}";
    }
}
