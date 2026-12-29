using System.Globalization;
using System.Text.Json;
using Dapper;
using TheBook.Core;

namespace TheBook.Data.ImportExport;

/// <summary>
/// Exports the full book — settings, chart of accounts, cost categories and
/// centres, bills and allocations, vouchers (including FX, cost-centre, and
/// bill allocations), flow templates and runs, and numbering state — as one
/// JSON document. Identifiers are the stored UUIDs, and records are written in
/// stable order, so exporting the same book twice yields identical bytes.
/// Export only; there is no JSON import.
/// </summary>
public static class JsonExporter
{
    private const string SchemaName = "the-book.export";
    private const int SchemaVersion = 5;

    public static async Task ExportBookAsync(
        BookSession session,
        Stream output,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(output);

        var accounts = await session.Connection.QueryAsync<AccountExportRow>(
            new CommandDefinition(
                """
                SELECT id, parent_id, code, name, type, is_group, is_active,
                       description, is_bill_wise, sort_order, created_at, updated_at
                FROM accounts
                ORDER BY code;
                """,
                cancellationToken: cancellationToken));

        var bills = await session.Connection.QueryAsync<BillExportRow>(
            new CommandDefinition(
                """
                SELECT b.id, b.account_id, b.bill_number, b.bill_date, b.due_date,
                       b.original_amount_minor, b.created_by_line_id, b.created_at
                FROM bills b
                INNER JOIN accounts a ON a.id = b.account_id
                ORDER BY a.code, b.bill_date, b.bill_number COLLATE NOCASE, b.id;
                """,
                cancellationToken: cancellationToken));

        var costCategories = await session.Connection.QueryAsync<CategoryExportRow>(
            new CommandDefinition(
                """
                SELECT id, name, is_active, sort_order, created_at, updated_at
                FROM cost_categories
                ORDER BY sort_order, name COLLATE NOCASE, id;
                """,
                cancellationToken: cancellationToken));

        var costCentres = await session.Connection.QueryAsync<CentreExportRow>(
            new CommandDefinition(
                """
                SELECT id, category_id, parent_id, code, name, is_group, is_active,
                       description, sort_order, created_at, updated_at
                FROM cost_centres
                ORDER BY category_id, sort_order,
                         CASE WHEN code IS NULL THEN 1 ELSE 0 END,
                         code COLLATE NOCASE, name COLLATE NOCASE, id;
                """,
                cancellationToken: cancellationToken));

        var vouchers = await session.Connection.QueryAsync<VoucherExportRow>(
            new CommandDefinition(
                """
                SELECT id, type, number, date, narration, reference, flow_run_id,
                       reversal_of_id, is_reversal, is_reversed, created_at
                FROM vouchers
                ORDER BY created_at, number;
                """,
                cancellationToken: cancellationToken));

        var lines = (await session.Connection.QueryAsync<LineExportRow>(
            new CommandDefinition(
                """
                SELECT id, voucher_id, account_id, amount_minor, memo, sort_order,
                       currency_code, fx_rate, fx_amount_minor, fx_scale
                FROM voucher_lines
                ORDER BY voucher_id, sort_order, id;
                """,
                cancellationToken: cancellationToken)))
            .GroupBy(line => line.voucher_id)
            .ToDictionary(group => group.Key, group => group.ToList());

        var costAllocations = (await session.Connection.QueryAsync<AllocationExportRow>(
            new CommandDefinition(
                """
                SELECT id, voucher_line_id, cost_centre_id, amount_minor, sort_order
                FROM voucher_line_cost_allocations
                ORDER BY voucher_line_id, sort_order, id;
                """,
                cancellationToken: cancellationToken)))
            .GroupBy(allocation => allocation.voucher_line_id)
            .ToDictionary(group => group.Key, group => group.ToList());

        var billAllocations = (await session.Connection.QueryAsync<BillAllocationExportRow>(
            new CommandDefinition(
                """
                SELECT id, voucher_line_id, bill_id, allocation_type, amount_minor, sort_order
                FROM bill_allocations
                ORDER BY voucher_line_id, sort_order, id;
                """,
                cancellationToken: cancellationToken)))
            .GroupBy(allocation => allocation.voucher_line_id)
            .ToDictionary(group => group.Key, group => group.ToList());

        var templates = await session.Connection.QueryAsync<TemplateExportRow>(
            new CommandDefinition(
                """
                SELECT id, name, category, description, definition_json, is_active,
                       created_at, updated_at
                FROM flow_templates
                ORDER BY name COLLATE NOCASE, id;
                """,
                cancellationToken: cancellationToken));

        var runs = await session.Connection.QueryAsync<RunExportRow>(
            new CommandDefinition(
                """
                SELECT id, template_id, template_snapshot_json, inputs_json, created_at
                FROM flow_runs
                ORDER BY created_at, id;
                """,
                cancellationToken: cancellationToken));

        var sequences = await session.Connection.QueryAsync<SequenceExportRow>(
            new CommandDefinition(
                """
                SELECT prefix, fiscal_year, next_value
                FROM number_sequences
                ORDER BY prefix, fiscal_year;
                """,
                cancellationToken: cancellationToken));

        using var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });

        writer.WriteStartObject();
        writer.WriteString("schema", SchemaName);
        writer.WriteNumber("schemaVersion", SchemaVersion);

        writer.WriteStartObject("book");
        writer.WriteString("id", session.Connection.ExecuteScalar<string>(
            new CommandDefinition("SELECT id FROM book LIMIT 1;", cancellationToken: cancellationToken)));
        writer.WriteString("name", session.Settings.Name);
        writer.WriteString("legalName", await new BookRepository(session).GetLegalNameAsync(cancellationToken));
        writer.WriteString("baseCurrency", session.Settings.Currency);
        writer.WriteNumber("decimalPlaces", session.Settings.DecimalPlaces);
        writer.WriteNumber("fiscalYearStartMonth", session.Settings.FiscalYearStartMonth);
        writer.WriteString(
            "booksStartDate",
            session.Settings.BooksStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        writer.WriteString(
            "createdAt",
            session.Connection.ExecuteScalar<string>(
                new CommandDefinition("SELECT created_at FROM book LIMIT 1;", cancellationToken: cancellationToken)));
        writer.WriteEndObject();

        writer.WriteStartArray("accounts");
        foreach (var account in accounts)
        {
            writer.WriteStartObject();
            writer.WriteString("id", account.id);
            writer.WriteString("parentId", account.parent_id);
            writer.WriteString("code", account.code);
            writer.WriteString("name", account.name);
            writer.WriteString("type", account.type);
            writer.WriteBoolean("isGroup", account.is_group == 1);
            writer.WriteBoolean("isActive", account.is_active == 1);
            writer.WriteBoolean("isBillWise", account.is_bill_wise == 1);
            writer.WriteString("description", account.description);
            writer.WriteNumber("sortOrder", account.sort_order);
            writer.WriteString("createdAt", account.created_at);
            writer.WriteString("updatedAt", account.updated_at);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("bills");
        foreach (var bill in bills)
        {
            writer.WriteStartObject();
            writer.WriteString("id", bill.id);
            writer.WriteString("accountId", bill.account_id);
            writer.WriteString("billNumber", bill.bill_number);
            writer.WriteString("billDate", bill.bill_date);
            writer.WriteString("dueDate", bill.due_date);
            writer.WriteNumber("originalAmountMinor", bill.original_amount_minor);
            writer.WriteString("createdByLineId", bill.created_by_line_id);
            writer.WriteString("createdAt", bill.created_at);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("costCategories");
        foreach (var category in costCategories)
        {
            writer.WriteStartObject();
            writer.WriteString("id", category.id);
            writer.WriteString("name", category.name);
            writer.WriteBoolean("isActive", category.is_active == 1);
            writer.WriteNumber("sortOrder", category.sort_order);
            writer.WriteString("createdAt", category.created_at);
            writer.WriteString("updatedAt", category.updated_at);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("costCentres");
        foreach (var centre in costCentres)
        {
            writer.WriteStartObject();
            writer.WriteString("id", centre.id);
            writer.WriteString("categoryId", centre.category_id);
            writer.WriteString("parentId", centre.parent_id);
            writer.WriteString("code", centre.code);
            writer.WriteString("name", centre.name);
            writer.WriteBoolean("isGroup", centre.is_group == 1);
            writer.WriteBoolean("isActive", centre.is_active == 1);
            writer.WriteString("description", centre.description);
            writer.WriteNumber("sortOrder", centre.sort_order);
            writer.WriteString("createdAt", centre.created_at);
            writer.WriteString("updatedAt", centre.updated_at);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("vouchers");
        foreach (var voucher in vouchers)
        {
            writer.WriteStartObject();
            writer.WriteString("id", voucher.id);
            writer.WriteString("type", voucher.type);
            writer.WriteString("number", voucher.number);
            writer.WriteString("date", voucher.date);
            writer.WriteString("narration", voucher.narration);
            writer.WriteString("reference", voucher.reference);
            writer.WriteString("flowRunId", voucher.flow_run_id);
            writer.WriteString("reversalOfId", voucher.reversal_of_id);
            writer.WriteBoolean("isReversal", voucher.is_reversal == 1);
            writer.WriteBoolean("isReversed", voucher.is_reversed == 1);
            writer.WriteString("createdAt", voucher.created_at);

            writer.WriteStartArray("lines");
            if (lines.TryGetValue(voucher.id, out var voucherLines))
            {
                foreach (var line in voucherLines)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", line.id);
                    writer.WriteString("accountId", line.account_id);
                    writer.WriteNumber("amountMinor", line.amount_minor);
                    writer.WriteString("memo", line.memo);
                    writer.WriteNumber("sortOrder", line.sort_order);
                    writer.WriteString("currencyCode", line.currency_code);
                    writer.WriteString("fxRate", line.fx_rate);
                    if (line.fx_amount_minor is { } fxAmountMinor)
                        writer.WriteNumber("fxAmountMinor", fxAmountMinor);
                    else
                        writer.WriteNull("fxAmountMinor");
                    if (line.fx_scale is { } fxScale)
                        writer.WriteNumber("fxScale", fxScale);
                    else
                        writer.WriteNull("fxScale");
                    writer.WriteStartArray("costAllocations");
                    if (costAllocations.TryGetValue(line.id, out var lineAllocations))
                    {
                        foreach (var allocation in lineAllocations)
                        {
                            writer.WriteStartObject();
                            writer.WriteString("id", allocation.id);
                            writer.WriteString("costCentreId", allocation.cost_centre_id);
                            writer.WriteNumber("amountMinor", allocation.amount_minor);
                            writer.WriteNumber("sortOrder", allocation.sort_order);
                            writer.WriteEndObject();
                        }
                    }

                    writer.WriteEndArray();
                    writer.WriteStartArray("billAllocations");
                    if (billAllocations.TryGetValue(line.id, out var lineBillAllocations))
                    {
                        foreach (var allocation in lineBillAllocations)
                        {
                            writer.WriteStartObject();
                            writer.WriteString("id", allocation.id);
                            writer.WriteString("allocationType", allocation.allocation_type);
                            writer.WriteString("billId", allocation.bill_id);
                            writer.WriteNumber("amountMinor", allocation.amount_minor);
                            writer.WriteNumber("sortOrder", allocation.sort_order);
                            writer.WriteEndObject();
                        }
                    }

                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("flowTemplates");
        foreach (var template in templates)
        {
            writer.WriteStartObject();
            writer.WriteString("id", template.id);
            writer.WriteString("name", template.name);
            writer.WriteString("category", template.category);
            writer.WriteString("description", template.description);
            writer.WritePropertyName("definition");
            writer.WriteRawValue(template.definition_json, skipInputValidation: true);
            writer.WriteBoolean("isActive", template.is_active == 1);
            writer.WriteString("createdAt", template.created_at);
            writer.WriteString("updatedAt", template.updated_at);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("flowRuns");
        foreach (var run in runs)
        {
            writer.WriteStartObject();
            writer.WriteString("id", run.id);
            writer.WriteString("templateId", run.template_id);
            writer.WritePropertyName("templateSnapshot");
            writer.WriteRawValue(run.template_snapshot_json, skipInputValidation: true);
            writer.WritePropertyName("inputs");
            writer.WriteRawValue(run.inputs_json, skipInputValidation: true);
            writer.WriteString("createdAt", run.created_at);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("numberSequences");
        foreach (var sequence in sequences)
        {
            writer.WriteStartObject();
            writer.WriteString("prefix", sequence.prefix);
            writer.WriteNumber("fiscalYear", sequence.fiscal_year);
            writer.WriteNumber("nextValue", sequence.next_value);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        await writer.FlushAsync(cancellationToken);
    }

    private sealed record AccountExportRow(
        string id,
        string? parent_id,
        string code,
        string name,
        string type,
        long is_group,
        long is_active,
        string? description,
        long is_bill_wise,
        long sort_order,
        string created_at,
        string updated_at);

    private sealed record BillExportRow(
        string id,
        string account_id,
        string bill_number,
        string bill_date,
        string? due_date,
        long original_amount_minor,
        string? created_by_line_id,
        string created_at);

    private sealed record CategoryExportRow(
        string id,
        string name,
        long is_active,
        long sort_order,
        string created_at,
        string updated_at);

    private sealed record CentreExportRow(
        string id,
        string category_id,
        string? parent_id,
        string? code,
        string name,
        long is_group,
        long is_active,
        string? description,
        long sort_order,
        string created_at,
        string updated_at);

    private sealed record VoucherExportRow(
        string id,
        string type,
        string number,
        string date,
        string? narration,
        string? reference,
        string? flow_run_id,
        string? reversal_of_id,
        long is_reversal,
        long is_reversed,
        string created_at);

    private sealed record LineExportRow(
        string id,
        string voucher_id,
        string account_id,
        long amount_minor,
        string? memo,
        long sort_order,
        string? currency_code,
        string? fx_rate,
        long? fx_amount_minor,
        long? fx_scale);

    private sealed record AllocationExportRow(
        string id,
        string voucher_line_id,
        string cost_centre_id,
        long amount_minor,
        long sort_order);

    private sealed record BillAllocationExportRow(
        string id,
        string voucher_line_id,
        string? bill_id,
        string allocation_type,
        long amount_minor,
        long sort_order);

    private sealed record TemplateExportRow(
        string id,
        string name,
        string category,
        string? description,
        string definition_json,
        long is_active,
        string created_at,
        string updated_at);

    private sealed record RunExportRow(
        string id,
        string template_id,
        string template_snapshot_json,
        string inputs_json,
        string created_at);

    private sealed record SequenceExportRow(
        string prefix,
        long fiscal_year,
        long next_value);
}
