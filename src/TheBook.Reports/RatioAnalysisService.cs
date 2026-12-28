using System.Globalization;
using System.Text;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports;

/// <summary>
/// Builds a graceful ratio analysis: four totals-based ratios that need only the
/// statements' totals, followed by six classification-dependent ratios that are
/// computed only when the chart exposes recognizable Tally-style groups by name
/// or ancestry. Missing classification never invents a number from ledger names.
/// </summary>
public sealed class RatioAnalysisService
{
    private const int DaysPerYear = 365;

    private const string NoRevenueReason = "No revenue in this period";
    private const string EquityReason = "Equity is zero or negative";
    private const string CurrentLiabilitiesReason = "Current liabilities are zero or negative";
    private const string NoDirectIncomeReason = "No direct income in this period";
    private const string NoPurchasesReason = "No purchases in this period";

    /// <summary>
    /// Builds the ratio report for a period: the balance sheet is as of <paramref name="to"/>,
    /// and the profit and loss covers <paramref name="from"/> through <paramref name="to"/>.
    /// </summary>
    public async Task<RatioAnalysisReport> BuildAsync(
        BookSession session,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var balanceSheet = await new BalanceSheetService().BuildAsync(session, to, ct);
        var profitAndLoss = await new ProfitAndLossService().BuildAsync(session, from, to, ct);
        return Build(balanceSheet, profitAndLoss, session.Settings.DecimalPlaces, session.Settings.Currency);
    }

    /// <summary>
    /// Builds the ratio report from already-built statements. <paramref name="decimalPlaces"/>
    /// controls how the Working Capital amount is displayed (the numeric value is in major units).
    /// </summary>
    public RatioAnalysisReport Build(
        BalanceSheetReport balanceSheet,
        ProfitAndLossReport profitAndLoss,
        int decimalPlaces = 2,
        string currency = "")
    {
        ArgumentNullException.ThrowIfNull(balanceSheet);
        ArgumentNullException.ThrowIfNull(profitAndLoss);
        ArgumentNullException.ThrowIfNull(currency);
        if (decimalPlaces is < 0 or > 4)
        {
            throw new ArgumentOutOfRangeException(
                nameof(decimalPlaces),
                decimalPlaces,
                "Decimal places must be between 0 and 4.");
        }

        var balanceGroups = CollectGroups(balanceSheet.Rows.Select(row => ToGroupRow(row)));
        var profitGroups = CollectGroups(profitAndLoss.Rows.Select(row => ToGroupRow(row)));

        var revenue = profitAndLoss.Totals.RevenueMinor;
        var expenses = profitAndLoss.Totals.ExpensesMinor;
        var netProfit = profitAndLoss.Totals.NetProfitMinor;
        var liabilities = balanceSheet.Totals.LiabilitiesMinor;
        var equity = balanceSheet.Totals.EquityMinor;

        var items = new List<RatioItem>(10)
        {
            BuildNetProfitPercent(revenue, netProfit),
            BuildExpenseRatio(revenue, expenses),
            BuildDebtToEquity(liabilities, equity),
            BuildReturnOnEquity(netProfit, equity),
            BuildCurrentRatio(balanceGroups),
            BuildQuickRatio(balanceGroups),
            BuildWorkingCapital(balanceGroups, decimalPlaces, currency),
            BuildReceivableDays(balanceGroups, revenue),
            BuildPayableDays(balanceGroups, profitGroups),
            BuildGrossProfitPercent(profitGroups),
        };

        return new RatioAnalysisReport(items);
    }

    private static RatioItem BuildNetProfitPercent(long revenueMinor, long netProfitMinor)
    {
        const string key = "net-profit-percent";
        const string title = "Net Profit %";
        const string formula = "Net profit \u00f7 Revenue \u00d7 100";
        const string explanation = "How much of each unit of revenue remains as profit after all expenses.";

        if (revenueMinor <= 0)
        {
            return Unavailable(
                key, title, RatioCategory.Profitability, formula, explanation,
                RatioValueKind.Percent, RatioStatus.NotAvailable, NoRevenueReason);
        }

        var value = (decimal)netProfitMinor * 100m / revenueMinor;
        return Available(
            key, title, RatioCategory.Profitability, formula, explanation,
            RatioValueKind.Percent, value, FormatPercent(value));
    }

    private static RatioItem BuildExpenseRatio(long revenueMinor, long expensesMinor)
    {
        const string key = "expense-ratio-percent";
        const string title = "Expense Ratio %";
        const string formula = "Expenses \u00f7 Revenue \u00d7 100";
        const string explanation = "The share of revenue consumed by expenses for the period.";

        if (revenueMinor <= 0)
        {
            return Unavailable(
                key, title, RatioCategory.Profitability, formula, explanation,
                RatioValueKind.Percent, RatioStatus.NotAvailable, NoRevenueReason);
        }

        var value = (decimal)expensesMinor * 100m / revenueMinor;
        return Available(
            key, title, RatioCategory.Profitability, formula, explanation,
            RatioValueKind.Percent, value, FormatPercent(value));
    }

    private static RatioItem BuildDebtToEquity(long liabilitiesMinor, long equityMinor)
    {
        const string key = "debt-to-equity";
        const string title = "Debt-to-Equity";
        const string formula = "Total liabilities \u00f7 Total equity";
        const string explanation = "How much outside liability the book carries for every unit of owners' equity.";

        if (equityMinor <= 0)
        {
            return Unavailable(
                key, title, RatioCategory.Leverage, formula, explanation,
                RatioValueKind.Ratio, RatioStatus.NotAvailable, EquityReason);
        }

        var value = (decimal)liabilitiesMinor / equityMinor;
        return Available(
            key, title, RatioCategory.Leverage, formula, explanation,
            RatioValueKind.Ratio, value, FormatRatio(value));
    }

    private static RatioItem BuildReturnOnEquity(long netProfitMinor, long equityMinor)
    {
        const string key = "return-on-equity-percent";
        const string title = "Return on Equity %";
        const string formula = "Net profit \u00f7 Total equity \u00d7 100";
        const string explanation = "The profit earned on the owners' equity for the period.";

        if (equityMinor <= 0)
        {
            return Unavailable(
                key, title, RatioCategory.Profitability, formula, explanation,
                RatioValueKind.Percent, RatioStatus.NotAvailable, EquityReason);
        }

        var value = (decimal)netProfitMinor * 100m / equityMinor;
        return Available(
            key, title, RatioCategory.Profitability, formula, explanation,
            RatioValueKind.Percent, value, FormatPercent(value));
    }

    private static RatioItem BuildCurrentRatio(GroupTotals balanceGroups)
    {
        const string key = "current-ratio";
        const string title = "Current Ratio";
        const string formula = "Current assets \u00f7 Current liabilities";
        const string explanation = "The book's ability to cover short-term liabilities with short-term assets.";

        var missing = MissingCurrentGroups(balanceGroups);
        if (missing.Count > 0)
        {
            return NeedsClassification(
                key, title, RatioCategory.Liquidity, formula, explanation,
                RatioValueKind.Ratio, missing);
        }

        var currentLiabilities = balanceGroups[RecognizedGroup.CurrentLiabilities];
        if (currentLiabilities <= 0)
        {
            return Unavailable(
                key, title, RatioCategory.Liquidity, formula, explanation,
                RatioValueKind.Ratio, RatioStatus.NotAvailable, CurrentLiabilitiesReason);
        }

        var value = (decimal)balanceGroups[RecognizedGroup.CurrentAssets] / currentLiabilities;
        return Available(
            key, title, RatioCategory.Liquidity, formula, explanation,
            RatioValueKind.Ratio, value, FormatRatio(value));
    }

    private static RatioItem BuildQuickRatio(GroupTotals balanceGroups)
    {
        const string key = "quick-ratio";
        const string title = "Quick Ratio";
        const string formula = "(Current assets \u2212 Stock-in-Hand) \u00f7 Current liabilities";
        const string explanation = "Short-term cover after leaving Stock-in-Hand out of current assets.";

        var missing = MissingCurrentGroups(balanceGroups);
        if (missing.Count > 0)
        {
            return NeedsClassification(
                key, title, RatioCategory.Liquidity, formula, explanation,
                RatioValueKind.Ratio, missing);
        }

        var currentLiabilities = balanceGroups[RecognizedGroup.CurrentLiabilities];
        if (currentLiabilities <= 0)
        {
            return Unavailable(
                key, title, RatioCategory.Liquidity, formula, explanation,
                RatioValueKind.Ratio, RatioStatus.NotAvailable, CurrentLiabilitiesReason);
        }

        var stock = balanceGroups.Has(RecognizedGroup.StockInHand)
            ? balanceGroups[RecognizedGroup.StockInHand]
            : 0;
        var value = (decimal)(balanceGroups[RecognizedGroup.CurrentAssets] - stock) / currentLiabilities;
        return Available(
            key, title, RatioCategory.Liquidity, formula, explanation,
            RatioValueKind.Ratio, value, FormatRatio(value));
    }

    private static RatioItem BuildWorkingCapital(GroupTotals balanceGroups, int decimalPlaces, string currency)
    {
        const string key = "working-capital";
        const string title = "Working Capital";
        const string formula = "Current assets \u2212 Current liabilities";
        const string explanation = "The liquid cushion left after setting short-term liabilities aside.";

        var missing = MissingCurrentGroups(balanceGroups);
        if (missing.Count > 0)
        {
            return NeedsClassification(
                key, title, RatioCategory.Liquidity, formula, explanation,
                RatioValueKind.Amount, missing);
        }

        var minor = balanceGroups[RecognizedGroup.CurrentAssets] -
            balanceGroups[RecognizedGroup.CurrentLiabilities];
        var value = ToMajor(minor, decimalPlaces);
        return Available(
            key, title, RatioCategory.Liquidity, formula, explanation,
            RatioValueKind.Amount, value, FormatAmount(minor, decimalPlaces, currency));
    }

    private static RatioItem BuildReceivableDays(GroupTotals balanceGroups, long revenueMinor)
    {
        const string key = "receivable-days";
        const string title = "Receivable Days";
        const string formula = "Sundry debtors \u00f7 Revenue \u00d7 365";
        const string explanation = "The average number of days sales remain uncollected.";

        if (!balanceGroups.Has(RecognizedGroup.SundryDebtors))
        {
            return NeedsClassification(
                key, title, RatioCategory.Efficiency, formula, explanation,
                RatioValueKind.Days, ["sundry debtors"]);
        }

        if (revenueMinor <= 0)
        {
            return Unavailable(
                key, title, RatioCategory.Efficiency, formula, explanation,
                RatioValueKind.Days, RatioStatus.NotAvailable, NoRevenueReason);
        }

        var value = (decimal)balanceGroups[RecognizedGroup.SundryDebtors] * DaysPerYear / revenueMinor;
        return Available(
            key, title, RatioCategory.Efficiency, formula, explanation,
            RatioValueKind.Days, value, FormatDays(value));
    }

    private static RatioItem BuildPayableDays(GroupTotals balanceGroups, GroupTotals profitGroups)
    {
        const string key = "payable-days";
        const string title = "Payable Days";
        const string formula = "Sundry creditors \u00f7 Purchases \u00d7 365";
        const string explanation = "The average number of days the book takes to pay for purchases.";

        var missing = new List<string>(2);
        if (!balanceGroups.Has(RecognizedGroup.SundryCreditors))
        {
            missing.Add("sundry creditors");
        }

        if (!profitGroups.Has(RecognizedGroup.PurchaseAccounts))
        {
            missing.Add("purchase accounts");
        }

        if (missing.Count > 0)
        {
            return NeedsClassification(
                key, title, RatioCategory.Efficiency, formula, explanation,
                RatioValueKind.Days, missing);
        }

        var purchases = profitGroups[RecognizedGroup.PurchaseAccounts];
        if (purchases <= 0)
        {
            return Unavailable(
                key, title, RatioCategory.Efficiency, formula, explanation,
                RatioValueKind.Days, RatioStatus.NotAvailable, NoPurchasesReason);
        }

        var value = (decimal)balanceGroups[RecognizedGroup.SundryCreditors] * DaysPerYear / purchases;
        return Available(
            key, title, RatioCategory.Efficiency, formula, explanation,
            RatioValueKind.Days, value, FormatDays(value));
    }

    private static RatioItem BuildGrossProfitPercent(GroupTotals profitGroups)
    {
        const string key = "gross-profit-percent";
        const string title = "Gross Profit %";
        const string formula =
            "(Sales or direct income \u2212 Purchases or direct expenses) \u00f7 Sales or direct income \u00d7 100";
        const string explanation = "The margin left on sales and direct income before indirect expenses.";

        var hasDirectIncome =
            profitGroups.Has(RecognizedGroup.SalesAccounts) ||
            profitGroups.Has(RecognizedGroup.DirectIncomes);
        var hasDirectCost =
            profitGroups.Has(RecognizedGroup.PurchaseAccounts) ||
            profitGroups.Has(RecognizedGroup.DirectExpenses);

        var missing = new List<string>(2);
        if (!hasDirectIncome)
        {
            missing.Add("sales or direct income");
        }

        if (!hasDirectCost)
        {
            missing.Add("purchases or direct expenses");
        }

        if (missing.Count > 0)
        {
            return NeedsClassification(
                key, title, RatioCategory.Profitability, formula, explanation,
                RatioValueKind.Percent, missing);
        }

        var directIncome = profitGroups.UnionAmount(
            RecognizedGroup.SalesAccounts,
            RecognizedGroup.DirectIncomes);
        if (directIncome <= 0)
        {
            return Unavailable(
                key, title, RatioCategory.Profitability, formula, explanation,
                RatioValueKind.Percent, RatioStatus.NotAvailable, NoDirectIncomeReason);
        }

        var directCost = profitGroups.UnionAmount(
            RecognizedGroup.PurchaseAccounts,
            RecognizedGroup.DirectExpenses);
        var value = (decimal)(directIncome - directCost) * 100m / directIncome;
        return Available(
            key, title, RatioCategory.Profitability, formula, explanation,
            RatioValueKind.Percent, value, FormatPercent(value));
    }

    private static List<string> MissingCurrentGroups(GroupTotals balanceGroups)
    {
        var missing = new List<string>(2);
        if (!balanceGroups.Has(RecognizedGroup.CurrentAssets))
        {
            missing.Add("current assets");
        }

        if (!balanceGroups.Has(RecognizedGroup.CurrentLiabilities))
        {
            missing.Add("current liabilities");
        }

        return missing;
    }

    private static RatioItem Available(
        string key,
        string title,
        RatioCategory category,
        string formula,
        string explanation,
        RatioValueKind kind,
        decimal value,
        string valueText) =>
        new(
            key,
            title,
            category,
            formula,
            explanation,
            kind,
            value,
            valueText,
            RatioStatus.Available,
            string.Empty);

    private static RatioItem NeedsClassification(
        string key,
        string title,
        RatioCategory category,
        string formula,
        string explanation,
        RatioValueKind kind,
        IReadOnlyList<string> missing) =>
        Unavailable(
            key,
            title,
            category,
            formula,
            explanation,
            kind,
            RatioStatus.NeedsClassification,
            MissingGroupsReason(missing));

    private static RatioItem Unavailable(
        string key,
        string title,
        RatioCategory category,
        string formula,
        string explanation,
        RatioValueKind kind,
        RatioStatus status,
        string reason) =>
        new(
            key,
            title,
            category,
            formula,
            explanation,
            kind,
            null,
            string.Empty,
            status,
            reason);

    private static string MissingGroupsReason(IReadOnlyList<string> missing) =>
        missing.Count switch
        {
            1 => $"This book's chart doesn't group {missing[0]} yet.",
            2 => $"This book's chart doesn't group {missing[0]} and {missing[1]} yet.",
            _ => $"This book's chart doesn't group " +
                $"{string.Join(", ", missing.Take(missing.Count - 1))} and {missing[^1]} yet.",
        };

    private static GroupRow ToGroupRow(BalanceSheetRow row) =>
        new(row.AccountId, row.ParentId, row.Name, row.IsGroup, row.IsSynthetic, row.AmountMinor);

    private static GroupRow ToGroupRow(ProfitAndLossRow row) =>
        new(row.AccountId, row.ParentId, row.Name, row.IsGroup, false, row.AmountMinor);

    private static GroupTotals CollectGroups(IEnumerable<GroupRow> rows)
    {
        var materialized = rows as IReadOnlyList<GroupRow> ?? rows.ToList();
        var byId = new Dictionary<Guid, GroupRow>(materialized.Count);
        foreach (var row in materialized)
        {
            byId[row.Id] = row;
        }

        var totals = new GroupTotals();
        foreach (var row in materialized)
        {
            if (row.IsGroup && TryRecognize(row.Name, out var kind))
            {
                totals.MarkPresent(kind);
            }
        }

        foreach (var row in materialized)
        {
            if (row.IsGroup || row.IsSynthetic)
            {
                continue;
            }

            HashSet<RecognizedGroup>? matched = null;
            var parentId = row.ParentId;
            var steps = 0;
            while (parentId is Guid id && steps++ < 64 && byId.TryGetValue(id, out var parent))
            {
                if (parent.IsGroup && !parent.IsSynthetic && TryRecognize(parent.Name, out var kind))
                {
                    matched ??= new HashSet<RecognizedGroup>();
                    matched.Add(kind);
                }

                parentId = parent.ParentId;
            }

            if (matched is null)
            {
                continue;
            }

            foreach (var kind in matched)
            {
                totals.AddLeaf(kind, row.Id, row.AmountMinor);
            }
        }

        return totals;
    }

    private static bool TryRecognize(string name, out RecognizedGroup kind)
    {
        switch (Normalize(name))
        {
            case "current assets":
                kind = RecognizedGroup.CurrentAssets;
                return true;
            case "current liabilities":
                kind = RecognizedGroup.CurrentLiabilities;
                return true;
            case "stock in hand":
                kind = RecognizedGroup.StockInHand;
                return true;
            case "sundry debtors":
                kind = RecognizedGroup.SundryDebtors;
                return true;
            case "sundry creditors":
                kind = RecognizedGroup.SundryCreditors;
                return true;
            case "sales accounts":
            case "sales account":
                kind = RecognizedGroup.SalesAccounts;
                return true;
            case "purchase accounts":
            case "purchase account":
                kind = RecognizedGroup.PurchaseAccounts;
                return true;
            case "direct incomes":
            case "direct income":
                kind = RecognizedGroup.DirectIncomes;
                return true;
            case "direct expenses":
            case "direct expense":
                kind = RecognizedGroup.DirectExpenses;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    private static string Normalize(string name)
    {
        var builder = new StringBuilder(name.Length);
        var pendingSpace = false;
        foreach (var ch in name)
        {
            if (char.IsLetterOrDigit(ch))
            {
                if (pendingSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(char.ToLowerInvariant(ch));
                pendingSpace = false;
            }
            else
            {
                pendingSpace = true;
            }
        }

        return builder.ToString();
    }

    private static decimal Round(decimal value, int decimals)
    {
        var rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        return rounded == 0m ? 0m : rounded;
    }

    private static string FormatPercent(decimal value) =>
        Round(value, 1).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    private static string FormatRatio(decimal value) =>
        Round(value, 2).ToString("0.00", CultureInfo.InvariantCulture) + " : 1";

    private static string FormatDays(decimal value) =>
        Round(value, 1).ToString("0.0", CultureInfo.InvariantCulture) + " days";

    private static decimal ToMajor(long minorUnits, int decimalPlaces)
    {
        var factor = 1m;
        for (var i = 0; i < decimalPlaces; i++)
        {
            factor *= 10m;
        }

        return minorUnits / factor;
    }

    private static string FormatAmount(long minorUnits, int decimalPlaces, string currency) =>
        new Money(minorUnits, decimalPlaces, currency).Format(CultureInfo.InvariantCulture);

    private enum RecognizedGroup
    {
        CurrentAssets,
        CurrentLiabilities,
        StockInHand,
        SundryDebtors,
        SundryCreditors,
        SalesAccounts,
        PurchaseAccounts,
        DirectIncomes,
        DirectExpenses,
    }

    private readonly record struct GroupRow(
        Guid Id,
        Guid? ParentId,
        string Name,
        bool IsGroup,
        bool IsSynthetic,
        long AmountMinor);

    private sealed class GroupTotals
    {
        private readonly Dictionary<RecognizedGroup, long> _amounts = new();
        private readonly HashSet<RecognizedGroup> _present = new();
        private readonly Dictionary<RecognizedGroup, HashSet<Guid>> _leafIds = new();
        private readonly Dictionary<Guid, long> _leafAmounts = new();

        public bool Has(RecognizedGroup kind) => _present.Contains(kind);

        public long this[RecognizedGroup kind] => _amounts.GetValueOrDefault(kind);

        public void MarkPresent(RecognizedGroup kind) => _present.Add(kind);

        public void AddLeaf(RecognizedGroup kind, Guid leafId, long amount)
        {
            _amounts[kind] = _amounts.GetValueOrDefault(kind) + amount;
            if (!_leafIds.TryGetValue(kind, out var ids))
            {
                ids = [];
                _leafIds[kind] = ids;
            }

            ids.Add(leafId);
            _leafAmounts[leafId] = amount;
        }

        public long UnionAmount(params RecognizedGroup[] kinds)
        {
            long total = 0;
            var counted = new HashSet<Guid>();
            foreach (var kind in kinds)
            {
                if (!_leafIds.TryGetValue(kind, out var ids))
                {
                    continue;
                }

                foreach (var id in ids)
                {
                    if (counted.Add(id))
                    {
                        total += _leafAmounts[id];
                    }
                }
            }

            return total;
        }
    }
}
