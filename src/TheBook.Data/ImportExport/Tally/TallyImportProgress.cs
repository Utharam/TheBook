namespace TheBook.Data.ImportExport.Tally;

/// <summary>The phase of a streaming Tally XML operation.</summary>
public enum TallyImportPhase
{
    ReadingMasters,
    ScanningTransactions,
    Importing,
}

/// <summary>
/// One throttled progress snapshot for a streaming Tally XML scan/import.
/// Bytes track the transactions file; voucher counters let the UI show actual
/// work done. Callers receive at most a few updates per second.
/// </summary>
public sealed record TallyImportProgress(
    TallyImportPhase Phase,
    long BytesProcessed,
    long TotalBytes,
    int VouchersScanned,
    int VouchersWritten)
{
    public bool IsIndeterminate =>
        Phase == TallyImportPhase.ReadingMasters || TotalBytes <= 0;

    public double Fraction =>
        TotalBytes <= 0 ? 0d : Math.Clamp((double)BytesProcessed / TotalBytes, 0d, 1d);
}

/// <summary>A review produced by streaming the transactions file without retaining it.</summary>
public sealed record TallyImportPreview(
    TallyImportOptions Options,
    string? TallyCompanyName,
    TallyImportSummary Summary,
    IReadOnlyList<string> Errors)
{
    public bool HasErrors => Errors.Count > 0;
}
