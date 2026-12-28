using TheBook.Reports;
using Windows.Storage.Pickers;

namespace TheBook_App.Services;

/// <summary>One downloadable rendering of a report: its picker label, file extension, and content.</summary>
public sealed record ReportExportFormat(string Label, string Extension, string Content);

/// <summary>
/// Saves report text through the system file picker. The picker is initialized
/// with the main window's handle (required for unpackaged desktop apps); no
/// server or web view is involved.
/// </summary>
public static class ReportExport
{
    public static async Task<bool> ExportAsync(string suggestedName, IReadOnlyList<ReportExportFormat> formats)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestedName);
        ArgumentNullException.ThrowIfNull(formats);
        if (formats.Count == 0)
        {
            throw new ArgumentException("At least one export format is required.", nameof(formats));
        }

        var window = AppHost.MainWindow;
        if (window is null)
        {
            return false;
        }

        var picker = new FileSavePicker
        {
            SuggestedFileName = suggestedName,
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
        };
        foreach (var format in formats)
        {
            picker.FileTypeChoices.Add(format.Label, [format.Extension]);
        }

        WinRT.Interop.InitializeWithWindow.Initialize(
            picker,
            WinRT.Interop.WindowNative.GetWindowHandle(window));

        var file = await picker.PickSaveFileAsync();
        if (file is null)
        {
            return false;
        }

        var chosen = formats.FirstOrDefault(
            format => file.FileType.Equals(format.Extension, StringComparison.OrdinalIgnoreCase),
            formats[0]);
        if (chosen.Extension.Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            await Windows.Storage.FileIO.WriteBytesAsync(
                file,
                CsvFormatting.EncodeCsvFile(chosen.Content));
        }
        else
        {
            await Windows.Storage.FileIO.WriteTextAsync(file, chosen.Content);
        }

        return true;
    }

    public static async Task<bool> ExportBytesAsync(
        string suggestedName,
        string extension,
        string fileTypeLabel,
        byte[] content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestedName);
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileTypeLabel);
        ArgumentNullException.ThrowIfNull(content);

        var window = AppHost.MainWindow;
        if (window is null)
        {
            return false;
        }

        var picker = new FileSavePicker
        {
            SuggestedFileName = suggestedName,
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
        };
        picker.FileTypeChoices.Add(fileTypeLabel, [extension]);

        WinRT.Interop.InitializeWithWindow.Initialize(
            picker,
            WinRT.Interop.WindowNative.GetWindowHandle(window));

        var file = await picker.PickSaveFileAsync();
        if (file is null)
        {
            return false;
        }

        await Windows.Storage.FileIO.WriteBytesAsync(file, content);
        return true;
    }
}
