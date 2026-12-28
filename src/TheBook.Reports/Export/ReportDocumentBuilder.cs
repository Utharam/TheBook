using System.Globalization;
using TheBook.Contracts;
using TheBook.Core;

namespace TheBook.Reports;

/// <summary>
/// Builds the shared <see cref="ReportDocument"/> model from finished report objects.
/// </summary>
public static class ReportDocumentBuilder
{
    public static ReportDocument ForTrialBalance(TrialBalanceReport report, ReportRenderContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        var settings = context.Settings;
        var culture = CultureInfo.CurrentCulture;
        var decimals = settings.DecimalPlaces;
        var currency = settings.Currency;

        var openingFormat = DrCrFormat(decimals);
        var amountFormat = AmountFormat(decimals);

        var columns = new[]
        {
            new ReportColumn("Account", ReportCellAlignment.Left, 3.0),
            new ReportColumn("Opening", ReportCellAlignment.Right, 1.5, openingFormat),
            new ReportColumn("Debit", ReportCellAlignment.Right, 1.2, amountFormat),
            new ReportColumn("Credit", ReportCellAlignment.Right, 1.2, amountFormat),
            new ReportColumn("Closing", ReportCellAlignment.Right, 1.5, openingFormat),
        };

        var rows = new List<ReportRow>();
        foreach (var row in report.Rows)
        {
            var (openingText, openingSigned) = Balance(row.OpeningMinor, decimals, currency, culture);
            var (closingText, closingSigned) = Balance(row.ClosingMinor, decimals, currency, culture);

            rows.Add(new ReportRow(
                [
                    new ReportCell(Label(row.Code, row.Name)),
                    new ReportCell(openingText, row.OpeningMinor == 0 ? null : -openingSigned),
                    new ReportCell(Magnitude(row.DebitMinor, decimals, currency, culture), row.DebitMinor == 0 ? null : MagnitudeNumber(row.DebitMinor, decimals, currency)),
                    new ReportCell(Magnitude(row.CreditMinor, decimals, currency, culture), row.CreditMinor == 0 ? null : MagnitudeNumber(row.CreditMinor, decimals, currency)),
                    new ReportCell(closingText, row.ClosingMinor == 0 ? null : -closingSigned),
                ],
                Level: row.Level,
                IsGroup: row.IsGroup));
        }

        var totals = new List<ReportTotalLine>
        {
            new("Opening", Pair(report.Totals.OpeningDebitMinor, report.Totals.OpeningCreditMinor, decimals, currency, culture)),
            new("Debit", Magnitude(report.Totals.DebitMinor, decimals, currency, culture)),
            new("Credit", Magnitude(report.Totals.CreditMinor, decimals, currency, culture)),
            new("Closing", Pair(report.Totals.ClosingDebitMinor, report.Totals.ClosingCreditMinor, decimals, currency, culture)),
        };

        return new ReportDocument(
            "Trial Balance",
            context.PeriodText ?? string.Empty,
            columns,
            rows,
            totals,
            $"Amounts in {currency}",
            context.BookName,
            0);
    }

    public static ReportDocument ForProfitAndLoss(ProfitAndLossReport report, ReportRenderContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        var settings = context.Settings;
        var culture = CultureInfo.CurrentCulture;
        var decimals = settings.DecimalPlaces;
        var currency = settings.Currency;

        var amountFormat = AmountFormat(decimals);

        var columns = new[]
        {
            new ReportColumn("Code", ReportCellAlignment.Left, 1.0),
            new ReportColumn("Account", ReportCellAlignment.Left, 3.5),
            new ReportColumn("Amount", ReportCellAlignment.Right, 1.5, amountFormat),
        };

        var rows = new List<ReportRow>();
        var seenRevenue = false;
        var seenExpenses = false;
        foreach (var row in report.Rows)
        {
            if (row.Type == AccountType.Revenue && !seenRevenue)
            {
                rows.Add(SectionRow("Revenue"));
                seenRevenue = true;
            }
            else if (row.Type == AccountType.Expense && !seenExpenses)
            {
                rows.Add(SectionRow("Expenses"));
                seenExpenses = true;
            }

            rows.Add(new ReportRow(
                [
                    new ReportCell(row.Code ?? string.Empty),
                    new ReportCell(row.Name ?? string.Empty),
                    new ReportCell(Amount(row.AmountMinor, decimals, currency, culture), row.AmountMinor == 0 ? null : AmountNumber(row.AmountMinor, decimals, currency)),
                ],
                Level: row.Level,
                IsGroup: row.IsGroup));
        }

        var netLabel = report.Totals.NetProfitMinor >= 0 ? "Net profit" : "Loss";
        var totals = new List<ReportTotalLine>
        {
            new("Revenue", Amount(report.Totals.RevenueMinor, decimals, currency, culture)),
            new("Expenses", Amount(report.Totals.ExpensesMinor, decimals, currency, culture)),
            new(netLabel, Amount(report.Totals.NetProfitMinor, decimals, currency, culture)),
        };

        return new ReportDocument(
            "Profit & Loss",
            context.PeriodText ?? string.Empty,
            columns,
            rows,
            totals,
            $"Amounts in {currency}",
            context.BookName,
            1);
    }

    public static ReportDocument ForBalanceSheet(BalanceSheetReport report, ReportRenderContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        var settings = context.Settings;
        var culture = CultureInfo.CurrentCulture;
        var decimals = settings.DecimalPlaces;
        var currency = settings.Currency;

        var amountFormat = AmountFormat(decimals);

        var columns = new[]
        {
            new ReportColumn("Code", ReportCellAlignment.Left, 1.0),
            new ReportColumn("Account", ReportCellAlignment.Left, 3.5),
            new ReportColumn("Amount", ReportCellAlignment.Right, 1.5, amountFormat),
        };

        var rows = new List<ReportRow>();
        foreach (var row in report.Rows)
        {
            var isSection = row.Level == 0 && row.IsGroup && row.IsSynthetic;
            rows.Add(new ReportRow(
                [
                    new ReportCell(row.Code ?? string.Empty),
                    new ReportCell(row.Name ?? string.Empty),
                    new ReportCell(Amount(row.AmountMinor, decimals, currency, culture), row.AmountMinor == 0 ? null : AmountNumber(row.AmountMinor, decimals, currency)),
                ],
                Level: row.Level,
                IsGroup: row.IsGroup && !isSection,
                IsSection: isSection));
        }

        var diff = report.Totals.AssetsMinor - report.Totals.LiabilitiesMinor - report.Totals.EquityMinor;
        var finalLabel = report.Totals.IsBalanced
            ? "In balance"
            : $"Out of balance by {Amount(Math.Abs(diff), decimals, currency, culture)}";

        var totals = new List<ReportTotalLine>
        {
            new("Assets", Amount(report.Totals.AssetsMinor, decimals, currency, culture)),
            new("Liabilities", Amount(report.Totals.LiabilitiesMinor, decimals, currency, culture)),
            new("Equity", Amount(report.Totals.EquityMinor, decimals, currency, culture)),
            new(finalLabel, string.Empty),
        };

        return new ReportDocument(
            "Balance Sheet",
            context.PeriodText ?? string.Empty,
            columns,
            rows,
            totals,
            $"Amounts in {currency}",
            context.BookName,
            1);
    }

    private static ReportRow SectionRow(string label) =>
        new(
            [
                new ReportCell(string.Empty),
                new ReportCell(label),
                new ReportCell(string.Empty),
            ],
            Level: 0,
            IsSection: true);

    private static string Label(string? code, string? name)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return name ?? string.Empty;
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            return code!;
        }
        return $"{code} {name}";
    }

    private static string Amount(long minor, int decimals, string currency, CultureInfo culture) =>
        minor == 0 ? "\u2014" : new Money(minor, decimals, currency).Format(culture);

    private static decimal AmountNumber(long minor, int decimals, string currency) =>
        new Money(minor, decimals, currency).ToMajor();

    private static string Magnitude(long minor, int decimals, string currency, CultureInfo culture) =>
        minor == 0 ? "\u2014" : new Money(Math.Abs(minor), decimals, currency).Format(culture);

    private static decimal MagnitudeNumber(long minor, int decimals, string currency) =>
        new Money(Math.Abs(minor), decimals, currency).ToMajor();

    private static string AmountFormat(int decimals) =>
        decimals == 0
            ? "#,##0;[Red](#,##0)"
            : $"#,##0.{new string('0', decimals)};[Red](#,##0.{new string('0', decimals)})";

    private static string DrCrFormat(int decimals) =>
        decimals == 0
            ? "#,##0\" Dr\";#,##0\" Cr\""
            : $"#,##0.{new string('0', decimals)}\" Dr\";#,##0.{new string('0', decimals)}\" Cr\"";

    private static (string Text, decimal Number) Balance(long signed, int decimals, string currency, CultureInfo culture)
    {
        var (magnitude, side) = BalanceSide.FromSigned(signed);
        var text = magnitude == 0 ? "\u2014" : $"{new Money(magnitude, decimals, currency).Format(culture)} {side}";
        var number = new Money(signed, decimals, currency).ToMajor();
        return (text, number);
    }

    private static string Pair(long debitMagnitude, long creditMagnitude, int decimals, string currency, CultureInfo culture)
    {
        var debit = debitMagnitude == 0 ? string.Empty : $"{new Money(debitMagnitude, decimals, currency).Format(culture)} Dr";
        var credit = creditMagnitude == 0 ? string.Empty : $"{new Money(creditMagnitude, decimals, currency).Format(culture)} Cr";
        return (debit, credit) switch
        {
            ("", "") => "\u2014",
            ("", _) => credit,
            (_, "") => debit,
            _ => $"{debit} / {credit}",
        };
    }
}