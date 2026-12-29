namespace TheBook_App.ViewModels;

/// <summary>One currency filter choice ("All currencies" carries a null code).</summary>
public sealed record CurrencyFilterOption(string Label, string? Code)
{
    public override string ToString() => Label;
}
