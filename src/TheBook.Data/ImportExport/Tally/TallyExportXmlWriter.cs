using System.Globalization;
using System.Text;
using System.Xml;
using TheBook.Core;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Writes a validated Tally export plan as Masters.xml and Transactions.xml.
/// Existing targets are never overwritten; both files are fully written to
/// temporary files before either is moved into place, and partial output is
/// deleted if writing fails.
/// </summary>
public static class TallyExportXmlWriter
{
    public const string MastersFileName = "Masters.xml";
    public const string TransactionsFileName = "Transactions.xml";

    private const string UdfNamespace = "TallyUDF";
    private const string AccountingVoucherView = "Accounting Voucher View";

    private static readonly XmlWriterSettings WriterSettings = new()
    {
        Async = true,
        CheckCharacters = true,
        CloseOutput = false,
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        Indent = true,
        NewLineHandling = NewLineHandling.Entitize,
        OmitXmlDeclaration = false,
    };

    public static async Task<TallyExportFileResult> WriteAsync(
        TallyExportPlan plan,
        string folder,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        if (plan.HasErrors)
        {
            throw new InvalidOperationException(
                "The Tally export plan has errors and cannot be written: " +
                string.Join(" ", plan.Errors));
        }

        if (plan.DecimalPlaces is < 0 or > 4)
        {
            throw new InvalidOperationException(
                $"The Tally export plan has {plan.DecimalPlaces} decimal places; expected 0 to 4.");
        }

        string fullFolder;
        try
        {
            fullFolder = Path.GetFullPath(folder);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException("The export folder path is not valid.", nameof(folder), ex);
        }

        if (!Directory.Exists(fullFolder))
        {
            throw new DirectoryNotFoundException($"The export folder '{fullFolder}' does not exist.");
        }

        var mastersPath = Path.Combine(fullFolder, MastersFileName);
        var transactionsPath = Path.Combine(fullFolder, TransactionsFileName);
        ThrowIfTargetExists(mastersPath);
        ThrowIfTargetExists(transactionsPath);

        var mastersTemp = TempPath(mastersPath);
        var transactionsTemp = TempPath(transactionsPath);
        var mastersMoved = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WriteMastersAsync(plan, mastersTemp, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await WriteTransactionsAsync(plan, transactionsTemp, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            File.Move(mastersTemp, mastersPath);
            mastersMoved = true;
            File.Move(transactionsTemp, transactionsPath);
            return new TallyExportFileResult(mastersPath, transactionsPath);
        }
        catch
        {
            DeleteQuietly(mastersTemp);
            DeleteQuietly(transactionsTemp);
            if (mastersMoved)
            {
                DeleteQuietly(mastersPath);
            }

            throw;
        }
    }

    private static async Task WriteMastersAsync(
        TallyExportPlan plan,
        string path,
        CancellationToken cancellationToken)
    {
        await WriteXmlFileAsync(
            path,
            async writer =>
            {
                await writer.WriteStartDocumentAsync();
                await WriteStartElementAsync(writer, "ENVELOPE");

                await WriteStartElementAsync(writer, "HEADER");
                await WriteElementAsync(writer, "TALLYREQUEST", "Import Data");
                await writer.WriteEndElementAsync();

                await WriteStartElementAsync(writer, "BODY");
                await WriteStartElementAsync(writer, "IMPORTDATA");
                await WriteStartElementAsync(writer, "REQUESTDESC");
                await WriteElementAsync(writer, "REPORTNAME", "All Masters");
                await writer.WriteEndElementAsync();
                await WriteStartElementAsync(writer, "REQUESTDATA");

                await WriteStartElementAsync(writer, "TALLYMESSAGE");
                await writer.WriteAttributeStringAsync("xmlns", "UDF", null, UdfNamespace);

                foreach (var group in plan.CustomGroups)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await WriteStartElementAsync(writer, "GROUP");
                    await writer.WriteAttributeStringAsync(null, "NAME", null, group.Name);
                    await writer.WriteAttributeStringAsync(null, "ACTION", null, "Create");
                    await WriteElementAsync(writer, "NAME", group.Name);
                    await WriteElementAsync(writer, "PARENT", group.ParentName);
                    await writer.WriteEndElementAsync();
                }

                foreach (var ledger in plan.Ledgers)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await WriteStartElementAsync(writer, "LEDGER");
                    await writer.WriteAttributeStringAsync(null, "NAME", null, ledger.Name);
                    await writer.WriteAttributeStringAsync(null, "ACTION", null, "Create");
                    await WriteElementAsync(writer, "NAME", ledger.Name);
                    await WriteElementAsync(writer, "PARENT", ledger.ParentGroupName);
                    if (ledger.OpeningMinor != 0)
                    {
                        await WriteElementAsync(
                            writer,
                            "OPENINGBALANCE",
                            FormatAmount(ledger.OpeningMinor, plan));
                    }

                    await writer.WriteEndElementAsync();
                }

                await writer.WriteEndElementAsync(); // TALLYMESSAGE
                await writer.WriteEndElementAsync(); // REQUESTDATA
                await writer.WriteEndElementAsync(); // IMPORTDATA
                await writer.WriteEndElementAsync(); // BODY
                await writer.WriteEndElementAsync(); // ENVELOPE
                await writer.WriteEndDocumentAsync();
            },
            cancellationToken);
    }

    private static async Task WriteTransactionsAsync(
        TallyExportPlan plan,
        string path,
        CancellationToken cancellationToken)
    {
        await WriteXmlFileAsync(
            path,
            async writer =>
            {
                await writer.WriteStartDocumentAsync();
                await WriteStartElementAsync(writer, "ENVELOPE");

                await WriteStartElementAsync(writer, "HEADER");
                await WriteElementAsync(writer, "TALLYREQUEST", "Import Data");
                await writer.WriteEndElementAsync();

                await WriteStartElementAsync(writer, "BODY");
                await WriteStartElementAsync(writer, "IMPORTDATA");
                await WriteStartElementAsync(writer, "REQUESTDESC");
                await WriteElementAsync(writer, "REPORTNAME", "Vouchers");
                await writer.WriteEndElementAsync();
                await WriteStartElementAsync(writer, "REQUESTDATA");

                foreach (var voucher in plan.Vouchers)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var typeName = VoucherTypeName(voucher);
                    var isInvoice = voucher.Type is VoucherType.Sales or VoucherType.Purchase;

                    await WriteStartElementAsync(writer, "TALLYMESSAGE");
                    await writer.WriteAttributeStringAsync("xmlns", "UDF", null, UdfNamespace);

                    await WriteStartElementAsync(writer, "VOUCHER");
                    await writer.WriteAttributeStringAsync(null, "VCHTYPE", null, typeName);
                    await writer.WriteAttributeStringAsync(null, "ACTION", null, "Create");
                    await writer.WriteAttributeStringAsync(null, "OBJVIEW", null, AccountingVoucherView);

                    await WriteElementAsync(
                        writer,
                        "DATE",
                        voucher.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                    await WriteElementAsync(writer, "VOUCHERTYPENAME", typeName);
                    await WriteElementAsync(writer, "VOUCHERNUMBER", voucher.Number);
                    if (!string.IsNullOrWhiteSpace(voucher.Reference))
                    {
                        await WriteElementAsync(writer, "REFERENCE", voucher.Reference);
                    }

                    if (!string.IsNullOrWhiteSpace(voucher.Narration))
                    {
                        await WriteElementAsync(writer, "NARRATION", voucher.Narration);
                    }

                    await WriteElementAsync(writer, "PERSISTEDVIEW", AccountingVoucherView);
                    if (isInvoice)
                    {
                        await WriteElementAsync(writer, "ISINVOICE", "No");
                    }

                    var entryElement = isInvoice ? "LEDGERENTRIES.LIST" : "ALLLEDGERENTRIES.LIST";
                    foreach (var line in voucher.Lines)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await WriteStartElementAsync(writer, entryElement);
                        await WriteElementAsync(writer, "LEDGERNAME", line.LedgerName);
                        await WriteElementAsync(
                            writer,
                            "ISDEEMEDPOSITIVE",
                            line.AmountMinor < 0 ? "Yes" : "No");
                        await WriteElementAsync(writer, "AMOUNT", FormatAmount(line.AmountMinor, plan));
                        await writer.WriteEndElementAsync();
                    }

                    await writer.WriteEndElementAsync(); // VOUCHER
                    await writer.WriteEndElementAsync(); // TALLYMESSAGE
                }

                await writer.WriteEndElementAsync(); // REQUESTDATA
                await writer.WriteEndElementAsync(); // IMPORTDATA
                await writer.WriteEndElementAsync(); // BODY
                await writer.WriteEndElementAsync(); // ENVELOPE
                await writer.WriteEndDocumentAsync();
            },
            cancellationToken);
    }

    private static async Task WriteXmlFileAsync(
        string path,
        Func<XmlWriter, Task> writeAsync,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var writer = XmlWriter.Create(stream, WriterSettings);
        cancellationToken.ThrowIfCancellationRequested();
        await writeAsync(writer);
        await writer.FlushAsync();
    }

    private static Task WriteStartElementAsync(XmlWriter writer, string localName) =>
        writer.WriteStartElementAsync(null, localName, null);

    private static Task WriteElementAsync(XmlWriter writer, string localName, string value) =>
        writer.WriteElementStringAsync(null, localName, null, value);

    private static string VoucherTypeName(TallyExportVoucher voucher) =>
        voucher.Type switch
        {
            VoucherType.Journal => "Journal",
            VoucherType.Receipt => "Receipt",
            VoucherType.Payment => "Payment",
            VoucherType.Contra => "Contra",
            VoucherType.Sales => "Sales",
            VoucherType.Purchase => "Purchase",
            _ => throw new InvalidOperationException(
                $"Voucher '{voucher.Number}' has unsupported Tally voucher type {voucher.Type}."),
        };

    private static string FormatAmount(long minorUnits, TallyExportPlan plan)
    {
        var money = new Money(minorUnits, plan.DecimalPlaces, plan.Currency);
        return money.ToMajor().ToString(
            "F" + plan.DecimalPlaces.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
    }

    private static string TempPath(string targetPath) =>
        targetPath + ".tmp-" + Guid.NewGuid().ToString("N");

    private static void ThrowIfTargetExists(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
        {
            throw new IOException($"The export file '{path}' already exists.");
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup; the original failure is what matters.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup; the original failure is what matters.
        }
    }
}
