using System.Text;
using TheBook.Agent;
using TheBook.Data;

namespace TheBook.Mcp;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        string? bookPath = null;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg == "--book")
            {
                if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    Console.Error.WriteLine("TheBook.Mcp: --book requires a path to a .ledger file.");
                    return 2;
                }

                bookPath = args[++i];
            }
            else if (arg.StartsWith("--book=", StringComparison.Ordinal))
            {
                var value = arg["--book=".Length..];
                if (string.IsNullOrWhiteSpace(value))
                {
                    Console.Error.WriteLine("TheBook.Mcp: --book requires a path to a .ledger file.");
                    return 2;
                }

                bookPath = value;
            }
            else if (arg is "--help" or "-h")
            {
                WriteUsage(Console.Out);
                return 0;
            }
            else
            {
                Console.Error.WriteLine($"TheBook.Mcp: unknown argument '{arg}'.");
                WriteUsage(Console.Error);
                return 2;
            }
        }

        if (string.IsNullOrWhiteSpace(bookPath))
        {
            var fromEnvironment = Environment.GetEnvironmentVariable("THEBOOK_BOOK");
            bookPath = string.IsNullOrWhiteSpace(fromEnvironment) ? null : fromEnvironment.Trim();
        }

        try
        {
            Console.InputEncoding = new UTF8Encoding(false);
            Console.OutputEncoding = new UTF8Encoding(false);
        }
        catch (Exception)
        {
            // Redirected or unusual consoles may not allow encoding changes.
        }

        var bookUsername = Environment.GetEnvironmentVariable("THEBOOK_BOOK_USER");
        var bookPassword = Environment.GetEnvironmentVariable("THEBOOK_BOOK_PASSWORD");
        bookUsername = string.IsNullOrWhiteSpace(bookUsername) ? null : bookUsername.Trim();
        bookPassword = string.IsNullOrEmpty(bookPassword) ? null : bookPassword;

        await using var host = new BookToolHost(
            bookPath,
            bookUsername: bookUsername,
            bookPassword: bookPassword);
        Console.Error.WriteLine(host.BookPath is null
            ? "TheBook.Mcp ready on stdio. No book selected: pass --book <path> or set THEBOOK_BOOK."
            : $"TheBook.Mcp ready on stdio. Book: {host.BookPath}");
        if (host.BookPath is not null && BookSecurityStore.IsProtected(host.BookPath) && bookPassword is null)
        {
            Console.Error.WriteLine(
                "TheBook.Mcp: this book is encrypted. Set THEBOOK_BOOK_PASSWORD (and optional " +
                "THEBOOK_BOOK_USER, default admin) in the MCP client's environment to allow read-only access.");
        }

        var server = new McpProtocolServer(Console.In, Console.Out, host, Console.Error);
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        try
        {
            await server.RunAsync(cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C: exit cleanly.
        }

        return 0;
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("Usage: TheBook.Mcp [--book <path-to-.ledger>]");
        writer.WriteLine("Runs a read-only Model Context Protocol server over stdio (newline-delimited JSON-RPC 2.0).");
        writer.WriteLine("If --book is omitted, the THEBOOK_BOOK environment variable is used.");
        writer.WriteLine("Encrypted books: set THEBOOK_BOOK_PASSWORD and optional THEBOOK_BOOK_USER (default admin).");
    }
}
