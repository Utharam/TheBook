namespace TheBook.Core;

/// <summary>
/// Human-facing voucher numbers of the form PREFIX-YYYY-0000.
/// </summary>
public static class VoucherNumbering
{
    public static string PrefixFor(VoucherType type, bool isReversal)
    {
        if (isReversal)
            return "REV";

        return type switch
        {
            VoucherType.Opening => "OP",
            VoucherType.Journal => "JV",
            VoucherType.Receipt => "RV",
            VoucherType.Payment => "PV",
            VoucherType.Contra => "CV",
            VoucherType.Sales => "SL",
            VoucherType.Purchase => "PU",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown voucher type.")
        };
    }

    public static string Format(string prefix, int fiscalYear, int sequence)
        => $"{prefix}-{fiscalYear}-{sequence:0000}";
}
