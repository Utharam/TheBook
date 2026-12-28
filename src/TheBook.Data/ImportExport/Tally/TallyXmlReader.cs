using System.Globalization;
using System.Text;
using System.Xml;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Reads TallyPrime XML exports (masters and transactions) through the
/// sanitizing reader. Only one TALLYMESSAGE subtree is parsed at a time, so
/// large exports are never loaded into a DOM.
/// </summary>
public static class TallyXmlReader
{
    public static Task<TallyMasterExport> ReadMastersAsync(
        Stream xml,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(xml);
        return Task.Run(() => ReadMasters(xml, cancellationToken), cancellationToken);
    }

    public static Task<TallyVoucherExport> ReadTransactionsAsync(
        Stream xml,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(xml);
        return Task.Run(() => ReadTransactions(xml, cancellationToken), cancellationToken);
    }

    private static TallyMasterExport ReadMasters(Stream xml, CancellationToken cancellationToken)
    {
        string? companyName = null;
        var state = new MasterState();

        ReadEnvelope(
            xml,
            cancellationToken,
            reader =>
            {
                var name = ReadCompanyName(reader);
                if (companyName is null)
                {
                    companyName = name;
                }
            },
            reader => ReadMasterMessage(reader, state));

        return new TallyMasterExport(
            companyName,
            state.Groups,
            state.Ledgers,
            state.BaseCurrencyCode,
            state.BaseCurrencyDecimals);
    }

    private static TallyVoucherExport ReadTransactions(Stream xml, CancellationToken cancellationToken)
    {
        var vouchers = new List<TallyVoucherRecord>();
        var companyName = StreamTransactions(xml, cancellationToken, vouchers.Add);
        return new TallyVoucherExport(companyName, vouchers);
    }

    /// <summary>
    /// Streams vouchers from a Tally transactions export without retaining them.
    /// The callback owns each voucher; the reader yields only one TALLYMESSAGE
    /// subtree at a time. Returns the first SVCURRENTCOMPANY value seen.
    /// </summary>
    internal static string? StreamTransactions(
        Stream xml,
        CancellationToken cancellationToken,
        Action<TallyVoucherRecord> onVoucher)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(onVoucher);

        string? companyName = null;
        ReadEnvelope(
            xml,
            cancellationToken,
            reader =>
            {
                var name = ReadCompanyName(reader);
                if (companyName is null)
                {
                    companyName = name;
                }
            },
            reader => ForEachDirectChild(reader, child =>
            {
                if (child.LocalName == "VOUCHER")
                {
                    onVoucher(ReadVoucher(child));
                }
                else
                {
                    child.Skip();
                }
            }));

        return companyName;
    }

    private static void ReadEnvelope(
        Stream xml,
        CancellationToken cancellationToken,
        Action<XmlReader> onRequestDesc,
        Action<XmlReader> onTallyMessage)
    {
        using var streamReader = new StreamReader(xml, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        using var sanitizer = new TallyXmlSanitizingReader(streamReader);
        using var reader = XmlReader.Create(
            sanitizer,
            new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            });

        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "ENVELOPE")
        {
            throw new InvalidDataException("The XML file is not a Tally ENVELOPE export.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (reader.IsEmptyElement)
        {
            return;
        }

        var rootDepth = reader.Depth;
        var moved = reader.Read();
        while (moved && reader.Depth > rootDepth)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reader.NodeType == XmlNodeType.Element &&
                reader.LocalName is "REQUESTDESC" or "TALLYMESSAGE")
            {
                if (reader.LocalName == "REQUESTDESC")
                {
                    onRequestDesc(reader);
                }
                else
                {
                    onTallyMessage(reader);
                }

                // Handlers consume the element and leave the reader on the next node.
                moved = reader.NodeType != XmlNodeType.None;
                continue;
            }

            moved = reader.Read();
        }
    }

    private static string? ReadCompanyName(XmlReader reader)
    {
        string? companyName = null;

        ForEachDirectChild(reader, child =>
        {
            if (child.LocalName == "STATICVARIABLES")
            {
                ForEachDirectChild(child, variable =>
                {
                    if (variable.LocalName == "SVCURRENTCOMPANY")
                    {
                        var value = CleanText(variable.ReadElementContentAsString());
                        if (companyName is null)
                        {
                            companyName = value;
                        }
                    }
                    else
                    {
                        variable.Skip();
                    }
                });
            }
            else if (child.LocalName == "SVCURRENTCOMPANY")
            {
                var value = CleanText(child.ReadElementContentAsString());
                if (companyName is null)
                {
                    companyName = value;
                }
            }
            else
            {
                child.Skip();
            }
        });

        return companyName;
    }

    private static void ReadMasterMessage(XmlReader reader, MasterState state)
    {
        ForEachDirectChild(reader, child =>
        {
            switch (child.LocalName)
            {
                case "GROUP":
                    state.Groups.Add(ReadGroup(child));
                    break;
                case "LEDGER":
                    state.Ledgers.Add(ReadLedger(child));
                    break;
                case "CURRENCY":
                    if (state.CurrencySeen)
                    {
                        child.Skip();
                    }
                    else
                    {
                        state.CurrencySeen = true;
                        ReadCurrency(child, state);
                    }

                    break;
                default:
                    child.Skip();
                    break;
            }
        });
    }

    private static TallyGroupRecord ReadGroup(XmlReader reader)
    {
        var rawName = reader.GetAttribute("NAME") ?? string.Empty;
        string? parentName = null;
        var isRevenue = false;
        var isDeemedPositive = false;
        var isDeleted = false;

        ForEachDirectChild(reader, child =>
        {
            switch (child.LocalName)
            {
                case "PARENT":
                    parentName = CleanText(child.ReadElementContentAsString());
                    break;
                case "ISREVENUE":
                    isRevenue = ParseFlag(child.ReadElementContentAsString());
                    break;
                case "ISDEEMEDPOSITIVE":
                    isDeemedPositive = ParseFlag(child.ReadElementContentAsString());
                    break;
                case "ISDELETED":
                    isDeleted = ParseFlag(child.ReadElementContentAsString());
                    break;
                default:
                    child.Skip();
                    break;
            }
        });

        return new TallyGroupRecord(rawName, parentName, isRevenue, isDeemedPositive, isDeleted);
    }

    private static TallyLedgerRecord ReadLedger(XmlReader reader)
    {
        var rawName = reader.GetAttribute("NAME") ?? string.Empty;
        string? parentName = null;
        string? openingBalance = null;
        var isDeleted = false;

        ForEachDirectChild(reader, child =>
        {
            switch (child.LocalName)
            {
                case "PARENT":
                    parentName = CleanText(child.ReadElementContentAsString());
                    break;
                case "OPENINGBALANCE":
                    openingBalance = CleanText(child.ReadElementContentAsString());
                    break;
                case "ISDELETED":
                    isDeleted = ParseFlag(child.ReadElementContentAsString());
                    break;
                default:
                    child.Skip();
                    break;
            }
        });

        return new TallyLedgerRecord(rawName, parentName, openingBalance, isDeleted);
    }

    private static void ReadCurrency(XmlReader reader, MasterState state)
    {
        string? mailingName = null;
        string? expandedSymbol = null;
        int? decimalPlaces = null;

        ForEachDirectChild(reader, child =>
        {
            switch (child.LocalName)
            {
                case "MAILINGNAME":
                    mailingName = CleanText(child.ReadElementContentAsString());
                    break;
                case "EXPANDEDSYMBOL":
                    expandedSymbol = CleanText(child.ReadElementContentAsString());
                    break;
                case "DECIMALPLACES":
                    var value = CleanText(child.ReadElementContentAsString());
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                    {
                        decimalPlaces = parsed;
                    }

                    break;
                default:
                    child.Skip();
                    break;
            }
        });

        state.BaseCurrencyCode = mailingName ?? expandedSymbol;
        state.BaseCurrencyDecimals = decimalPlaces;
    }

    private static TallyVoucherRecord ReadVoucher(XmlReader reader)
    {
        var typeName = string.Empty;
        var voucherNumber = string.Empty;
        string? dateText = null;
        string? narration = null;
        string? reference = null;
        var isOptional = false;
        var isVoid = false;
        var isDeleted = false;
        var isCancelled = false;
        var isOpeningBalance = false;
        var lines = new List<TallyLedgerLineRecord>();

        ForEachDirectChild(reader, child =>
        {
            switch (child.LocalName)
            {
                case "VOUCHERTYPENAME":
                    typeName = CleanText(child.ReadElementContentAsString()) ?? string.Empty;
                    break;
                case "VOUCHERNUMBER":
                    voucherNumber = CleanText(child.ReadElementContentAsString()) ?? string.Empty;
                    break;
                case "DATE":
                    dateText = CleanText(child.ReadElementContentAsString());
                    break;
                case "NARRATION":
                    narration = CleanText(child.ReadElementContentAsString());
                    break;
                case "REFERENCE":
                    reference = CleanText(child.ReadElementContentAsString());
                    break;
                case "ISOPTIONAL":
                    isOptional = ParseFlag(child.ReadElementContentAsString());
                    break;
                case "ISVOID":
                    isVoid = ParseFlag(child.ReadElementContentAsString());
                    break;
                case "ISDELETED":
                    isDeleted = ParseFlag(child.ReadElementContentAsString());
                    break;
                case "ISCANCELLED":
                    isCancelled = ParseFlag(child.ReadElementContentAsString());
                    break;
                case "ISOPBALTRANSACTION":
                    isOpeningBalance = ParseFlag(child.ReadElementContentAsString());
                    break;
                case "ALLLEDGERENTRIES.LIST":
                case "LEDGERENTRIES.LIST":
                    ReadLedgerEntry(child, lines);
                    break;
                case "ALLINVENTORYENTRIES.LIST":
                case "INVENTORYENTRIES.LIST":
                    ReadInventoryEntry(child, lines);
                    break;
                default:
                    child.Skip();
                    break;
            }
        });

        return new TallyVoucherRecord(
            typeName,
            voucherNumber,
            dateText,
            narration,
            reference,
            isOptional,
            isVoid,
            isDeleted,
            isCancelled,
            isOpeningBalance,
            lines);
    }

    private static void ReadInventoryEntry(XmlReader reader, List<TallyLedgerLineRecord> lines)
    {
        ForEachDirectChild(reader, child =>
        {
            if (child.LocalName == "ACCOUNTINGALLOCATIONS.LIST")
            {
                ReadLedgerEntry(child, lines);
            }
            else
            {
                child.Skip();
            }
        });
    }

    private static void ReadLedgerEntry(XmlReader reader, List<TallyLedgerLineRecord> lines)
    {
        string? ledgerName = null;
        string? amount = null;

        ForEachDirectChild(reader, child =>
        {
            switch (child.LocalName)
            {
                case "LEDGERNAME":
                    ledgerName = child.ReadElementContentAsString();
                    break;
                case "AMOUNT":
                    amount = child.ReadElementContentAsString();
                    break;
                default:
                    child.Skip();
                    break;
            }
        });

        if (!string.IsNullOrWhiteSpace(ledgerName) || !string.IsNullOrWhiteSpace(amount))
        {
            lines.Add(new TallyLedgerLineRecord(ledgerName ?? string.Empty, CleanText(amount)));
        }
    }

    /// <summary>
    /// Visits the direct child elements of the element the reader is on. Each
    /// child is consumed before the next one is visited; when this returns the
    /// reader is positioned on the node after the parent element.
    /// </summary>
    private static void ForEachDirectChild(XmlReader reader, Action<XmlReader> onChild)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        var depth = reader.Depth;
        if (!reader.Read())
        {
            return;
        }

        while (reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == depth + 1)
            {
                onChild(reader);
                continue;
            }

            if (!reader.Read())
            {
                return;
            }
        }

        reader.Read();
    }

    private static bool ParseFlag(string? value) =>
        string.Equals(CleanText(value), "Yes", StringComparison.OrdinalIgnoreCase);

    private static string? CleanText(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private sealed class MasterState
    {
        public List<TallyGroupRecord> Groups { get; } = [];

        public List<TallyLedgerRecord> Ledgers { get; } = [];

        public bool CurrencySeen { get; set; }

        public string? BaseCurrencyCode { get; set; }

        public int? BaseCurrencyDecimals { get; set; }
    }
}
