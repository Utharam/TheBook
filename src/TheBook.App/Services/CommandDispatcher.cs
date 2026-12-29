using TheBook.Core;
using TheBook.Core.Commands;
using TheBook_App.ViewModels;

namespace TheBook_App.Services;

/// <summary>
/// Filters command availability against the open book and routes selected
/// commands through the shell's existing navigation entry points.
/// </summary>
public sealed class CommandDispatcher
{
    private readonly ShellViewModel _shell;

    public CommandDispatcher(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    public IReadOnlyList<AppCommand> AvailableCommands =>
        CommandCatalog.All.Where(CanExecute).ToList();

    public bool CanExecute(AppCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.RequiresBook && !_shell.HasBook)
        {
            return false;
        }

        // Sales & Purchase is hide-only: when the per-book flag is off, the
        // palette no longer offers new Sales/Purchase entries. Existing
        // vouchers stay visible and reversible.
        return command.Id is not ("entry.sales" or "entry.purchase") ||
            _shell.SalesPurchaseEnabled;
    }

    public void Execute(AppCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!CanExecute(command))
        {
            return;
        }

        if (string.Equals(command.Id, "audit.new-note", StringComparison.Ordinal))
        {
            _shell.RequestAuditNote();
            return;
        }

        if (string.Equals(command.Id, "book.features", StringComparison.Ordinal))
        {
            _shell.RequestFeatures();
            return;
        }

        if (string.Equals(command.Id, "audit.log", StringComparison.Ordinal))
        {
            _shell.RequestAuditLog();
            return;
        }

        if (string.Equals(command.Target, "ManualJournal", StringComparison.Ordinal))
        {
            var type = command.Id switch
            {
                "entry.receipt" => VoucherType.Receipt,
                "entry.payment" => VoucherType.Payment,
                "entry.contra" => VoucherType.Contra,
                "entry.sales" => VoucherType.Sales,
                "entry.purchase" => VoucherType.Purchase,
                _ => VoucherType.Journal,
            };

            _shell.RequestManualJournal(new ManualEntryRequest(type));
            return;
        }

        _shell.RequestNavigation(command.Target);
    }
}
