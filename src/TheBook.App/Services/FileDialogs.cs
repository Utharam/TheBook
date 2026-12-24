using Windows.Storage.Pickers;

namespace TheBook_App.Services;

/// <summary>
/// System file pickers for book files. Pickers are initialized with the main
/// window's handle (required for unpackaged desktop apps); no server or web
/// view is involved.
/// </summary>
public static class FileDialogs
{
    public static async Task<string?> PickSaveAsync(
        string suggestedFileName,
        string pickerLabel,
        string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestedFileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(pickerLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);

        var window = AppHost.MainWindow;
        if (window is null)
        {
            return null;
        }

        var picker = new FileSavePicker
        {
            SuggestedFileName = suggestedFileName,
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
        };
        picker.FileTypeChoices.Add(pickerLabel, [extension]);

        WinRT.Interop.InitializeWithWindow.Initialize(
            picker,
            WinRT.Interop.WindowNative.GetWindowHandle(window));

        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    public static async Task<string?> PickOpenAsync(string pickerLabel, string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pickerLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);

        var window = AppHost.MainWindow;
        if (window is null)
        {
            return null;
        }

        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
        };
        picker.FileTypeFilter.Add(extension);

        WinRT.Interop.InitializeWithWindow.Initialize(
            picker,
            WinRT.Interop.WindowNative.GetWindowHandle(window));

        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    public static async Task<string?> PickFolderAsync()
    {
        var window = AppHost.MainWindow;
        if (window is null)
        {
            return null;
        }

        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
        };
        picker.FileTypeFilter.Add("*");

        WinRT.Interop.InitializeWithWindow.Initialize(
            picker,
            WinRT.Interop.WindowNative.GetWindowHandle(window));

        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }
}
