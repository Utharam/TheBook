using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>One voucher line shown with natural Dr/Cr amounts.</summary>
public sealed record VoucherLineRow(Guid LineId, string AccountLabel, string DebitText, string CreditText, string Memo);

/// <summary>Another voucher from the same flow run.</summary>
public sealed record VoucherSummaryRow(Guid VoucherId, string Number, string DateText, string Type);

/// <summary>A reversal request captured by the page's dialog.</summary>
public sealed record ReversalRequest(DateOnly Date, string Narration);

/// <summary>
/// The voucher detail page state: metadata, lines, the reversal relationship,
/// and the siblings that share the voucher's flow run.
/// </summary>
public partial class VoucherDetailViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;

    /// <summary>The page shows the reverse dialog and returns the request, or null on cancel.</summary>
    public event Func<Task<ReversalRequest?>>? ReverseRequested;

    /// <summary>Raised so the page navigates to the duplicate pre-filled journal.</summary>
    public event Action<Guid>? DuplicateRequested;

    public VoucherDetailViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    public Voucher? Voucher { get; private set; }

    public ObservableCollection<VoucherLineRow> Lines { get; } = [];

    public ObservableCollection<VoucherSummaryRow> SiblingVouchers { get; } = [];

    [ObservableProperty]
    public partial bool NotFound { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    partial void OnErrorTextChanged(string value) =>
        OnPropertyChanged(nameof(HasErrorText));

    partial void OnStatusTextChanged(string value) =>
        OnPropertyChanged(nameof(HasStatusText));

    public bool HasErrorText => !string.IsNullOrEmpty(ErrorText);

    public bool HasStatusText => !string.IsNullOrEmpty(StatusText);

    /// <summary>Reversal created from this voucher, when it has one.</summary>
    public Voucher? ReversalVoucher { get; private set; }

    /// <summary>The voucher this one reverses, when it is itself a reversal.</summary>
    public Voucher? OriginalVoucher { get; private set; }

    public string Number => Voucher?.Number ?? string.Empty;

    public string TypeText => Voucher?.Type.ToString() ?? string.Empty;

    public string DateText => Voucher?.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture) ?? string.Empty;

    public string NarrationText => Voucher?.Narration ?? string.Empty;

    public string ReferenceText => Voucher?.Reference ?? string.Empty;

    /// <summary>True for a voucher that may be reversed once; a reversal itself can never be reversed.</summary>
    public bool CanReverse => Voucher is { IsReversal: false, IsReversed: false };

    public string ReversalStatusText
    {
        get
        {
            if (Voucher is null)
            {
                return string.Empty;
            }

            if (Voucher.IsReversal)
            {
                return OriginalVoucher is null
                    ? "Reversal voucher"
                    : $"Reversal of {OriginalVoucher.Number}";
            }

            return Voucher.IsReversed
                ? "Reversed"
                : "Not reversed";
        }
    }

    public bool ShowReversalLink => ReversalVoucher is not null;

    public string ReversalLinkText => ReversalVoucher is null
        ? string.Empty
        : $"Reversed by {ReversalVoucher.Number}";

    public bool ShowOriginalLink => Voucher?.IsReversal == true && OriginalVoucher is not null;

    public string OriginalLinkText => OriginalVoucher is null
        ? string.Empty
        : OriginalVoucher.Number;

    public Guid? ReversalVoucherId => ReversalVoucher?.Id;

    public Guid? OriginalVoucherId => Voucher?.ReversalOfId;

    public bool ShowSiblings => SiblingVouchers.Count > 0;

    public bool CanDuplicate => Voucher is not null;

    /// <summary>Loads one voucher with its lines, reversal links and flow-run siblings.</summary>
    public async Task LoadAsync(Guid voucherId)
    {
        var session = _shell.Session;
        if (session is null)
        {
            NotFound = true;
            ErrorText = "Open a book before viewing a voucher.";
            ClearVoucher();
            return;
        }

        var voucher = await new VoucherRepository(session).GetAsync(voucherId);
        if (voucher is null)
        {
            NotFound = true;
            ErrorText = $"No voucher with id {voucherId} exists in this book. " +
                "It may have been entered in another book.";
            ClearVoucher();
            return;
        }

        NotFound = false;
        ErrorText = string.Empty;
        Voucher = voucher;

        var accounts = (await new AccountRepository(session).GetAllAsync())
            .ToDictionary(a => a.Id);

        Lines.Clear();
        foreach (var line in voucher.Lines)
        {
            var label = accounts.TryGetValue(line.AccountId, out var account)
                ? $"{account.Code} {account.Name}"
                : "(unknown account)";
            Lines.Add(new VoucherLineRow(
                line.Id,
                label,
                line.AmountMinor < 0 ? FormatMinor(-line.AmountMinor, session.Settings) : string.Empty,
                line.AmountMinor > 0 ? FormatMinor(line.AmountMinor, session.Settings) : string.Empty,
                line.Memo ?? string.Empty));
        }

        var repository = new VoucherRepository(session);
        ReversalVoucher = await repository.GetReversalOfAsync(voucher.Id);
        OriginalVoucher = voucher.IsReversal && voucher.ReversalOfId is Guid originalId
            ? await repository.GetAsync(originalId)
            : null;

        SiblingVouchers.Clear();
        if (voucher.FlowRunId is Guid runId)
        {
            foreach (var sibling in await repository.GetByFlowRunAsync(runId))
            {
                if (sibling.Id == voucher.Id)
                {
                    continue;
                }

                SiblingVouchers.Add(new VoucherSummaryRow(
                    sibling.Id,
                    sibling.Number,
                    sibling.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
                    sibling.Type.ToString()));
            }
        }

        OnPropertyChanged(nameof(Voucher));
        OnPropertyChanged(nameof(Number));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(DateText));
        OnPropertyChanged(nameof(NarrationText));
        OnPropertyChanged(nameof(ReferenceText));
        OnPropertyChanged(nameof(CanReverse));
        OnPropertyChanged(nameof(ReversalStatusText));
        OnPropertyChanged(nameof(ShowReversalLink));
        OnPropertyChanged(nameof(ReversalLinkText));
        OnPropertyChanged(nameof(ShowOriginalLink));
        OnPropertyChanged(nameof(OriginalLinkText));
        OnPropertyChanged(nameof(ReversalVoucherId));
        OnPropertyChanged(nameof(OriginalVoucherId));
        OnPropertyChanged(nameof(ShowSiblings));
        OnPropertyChanged(nameof(CanDuplicate));
        ReverseCommand.NotifyCanExecuteChanged();
        DuplicateAsJournalCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanReverse))]
    private async Task ReverseAsync()
    {
        if (Voucher is null)
        {
            return;
        }

        ErrorText = string.Empty;
        ReversalRequest? request = null;
        if (ReverseRequested is not null)
        {
            request = await ReverseRequested();
        }

        if (request is null)
        {
            return;
        }

        var session = _shell.Session!;
        var result = await new PostingService(session).ReverseAsync(
            Voucher.Id,
            request.Date,
            string.IsNullOrWhiteSpace(request.Narration) ? null : request.Narration.Trim());
        if (!result.Success)
        {
            ErrorText = string.Join(" ", result.Errors);
            return;
        }

        StatusText = $"Voucher {Voucher.Number} was reversed by {result.Voucher!.Number}.";
        await LoadAsync(Voucher.Id);
    }

    [RelayCommand(CanExecute = nameof(CanDuplicate))]
    private void DuplicateAsJournal()
    {
        if (Voucher is null)
        {
            return;
        }

        ErrorText = string.Empty;
        DuplicateRequested?.Invoke(Voucher.Id);
    }

    private void ClearVoucher()
    {
        Voucher = null;
        ReversalVoucher = null;
        OriginalVoucher = null;
        Lines.Clear();
        SiblingVouchers.Clear();
        OnPropertyChanged(nameof(Voucher));
        OnPropertyChanged(nameof(Number));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(DateText));
        OnPropertyChanged(nameof(NarrationText));
        OnPropertyChanged(nameof(ReferenceText));
        OnPropertyChanged(nameof(CanReverse));
        OnPropertyChanged(nameof(ReversalStatusText));
        OnPropertyChanged(nameof(ShowReversalLink));
        OnPropertyChanged(nameof(ReversalLinkText));
        OnPropertyChanged(nameof(ShowOriginalLink));
        OnPropertyChanged(nameof(OriginalLinkText));
        OnPropertyChanged(nameof(ShowSiblings));
        OnPropertyChanged(nameof(CanDuplicate));
        ReverseCommand.NotifyCanExecuteChanged();
        DuplicateAsJournalCommand.NotifyCanExecuteChanged();
    }

    private static string FormatMinor(long minor, BookSettings settings) =>
        new Money(minor, settings.DecimalPlaces, settings.Currency).Format(CultureInfo.CurrentCulture);
}
