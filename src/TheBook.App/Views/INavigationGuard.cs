namespace TheBook_App.Views;

/// <summary>
/// Implemented by editors that hold unsaved work: the shell asks before
/// navigating away so a draft cannot be discarded silently.
/// </summary>
public interface INavigationGuard
{
    /// <summary>Returns true when leaving is allowed (clean or the user discarded).</summary>
    Task<bool> ConfirmLeaveAsync();
}
