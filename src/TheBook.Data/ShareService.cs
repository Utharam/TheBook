namespace TheBook.Data;

/// <summary>
/// Copies a book file to a new location. The service only copies: the caller
/// closes the session first (releasing the .lock) and reopens the source
/// afterwards. There is no merge and no sync in v1.
/// </summary>
public static class ShareService
{
    public static Task CopyAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var source = Path.GetFullPath(sourcePath);
        var destination = Path.GetFullPath(destinationPath);
        if (string.Equals(destination, source, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The destination must differ from the source book file.",
                nameof(destinationPath));
        }

        if (!File.Exists(source))
        {
            throw new FileNotFoundException("The book file does not exist.", source);
        }

        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = destination + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.Copy(source, temp);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temp, destination, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        return Task.CompletedTask;
    }

    private static void TryDelete(string path)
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
            // A held or disappearing file is not worth masking the copy failure.
        }
    }
}
