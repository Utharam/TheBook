using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Data.ImportExport.Tally;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// Cancellable progress dialog for streaming Tally XML scans and imports. It is
/// fed throttled <see cref="TallyImportProgress"/> snapshots, so updating it
/// never floods the WinUI dispatcher even for 300 MB files.
/// </summary>
public sealed class TallyImportProgressDialog : ContentDialog, IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private readonly TextBlock _status;
    private readonly TextBlock _detail;
    private readonly ProgressBar _bar;
    private bool _completed;

    public TallyImportProgressDialog(string title)
    {
        Title = title;
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Close;

        _status = new TextBlock
        {
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 15,
            TextWrapping = TextWrapping.Wrap,
            Text = "Starting…",
        };
        _detail = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Text = "Please wait — large files are streamed in batches.",
        };
        _bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            IsIndeterminate = true,
        };

        Content = new StackPanel
        {
            Spacing = 12,
            MinWidth = 420,
            Children = { _status, _bar, _detail },
        };

        Closing += OnClosing;
    }

    public CancellationToken Token => _cancellation.Token;

    public void Update(TallyImportProgress progress)
    {
        if (_completed)
        {
            return;
        }

        _bar.IsIndeterminate = progress.IsIndeterminate;
        if (!progress.IsIndeterminate)
        {
            _bar.Value = Math.Round(progress.Fraction * 100d);
        }

        _status.Text = progress.Phase switch
        {
            TallyImportPhase.ReadingMasters => "Reading Tally masters…",
            TallyImportPhase.ScanningTransactions =>
                $"Scanning transactions… {progress.VouchersScanned.ToString("N0", CultureInfo.CurrentCulture)} vouchers read",
            TallyImportPhase.Importing =>
                $"Importing… {progress.VouchersWritten.ToString("N0", CultureInfo.CurrentCulture)} vouchers written",
            _ => "Working…",
        };

        _detail.Text = progress.IsIndeterminate
            ? "Please wait — large files are streamed in batches."
            : $"{progress.Fraction.ToString("P0", CultureInfo.CurrentCulture)} · " +
              $"{FormatBytes(progress.BytesProcessed)} of {FormatBytes(progress.TotalBytes)}" +
              $" · {progress.VouchersScanned.ToString("N0", CultureInfo.CurrentCulture)} scanned" +
              (progress.Phase == TallyImportPhase.Importing
                  ? $" · {progress.VouchersWritten.ToString("N0", CultureInfo.CurrentCulture)} written"
                  : string.Empty);
    }

    public void Complete()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        try
        {
            Hide();
        }
        catch (Exception)
        {
            // The dialog was already closed by the system.
        }
    }

    public void Dispose() => _cancellation.Dispose();

    private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        if (_completed)
        {
            return;
        }

        // Keep the dialog up while the cancellation unwinds; the caller hides it
        // after the streaming operation stops.
        args.Cancel = true;
        if (!_cancellation.IsCancellationRequested)
        {
            _cancellation.Cancel();
            _status.Text = "Cancelling…";
            _bar.IsIndeterminate = true;
            _detail.Text = "Stopping safely — the new book file will be removed.";
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024L * 1024L)
        {
            return $"{bytes / (1024d * 1024d * 1024d):0.0} GB";
        }

        if (bytes >= 1024L * 1024L)
        {
            return $"{bytes / (1024d * 1024d):0.0} MB";
        }

        if (bytes >= 1024L)
        {
            return $"{bytes / 1024d:0.0} KB";
        }

        return $"{bytes} B";
    }
}
