using System.Globalization;

public static class GateText
{
    /// <summary>The share of the cases that passed, rounded to 4 decimals. Use it, so that every number is compared the same way.</summary>
    public static decimal Rate(IEnumerable<CaseResult> cases) =>
        cases.Any() ? Math.Round((decimal)cases.Count(c => c.Passed) / cases.Count(), 4) : 0;

    /// <summary>Tokens per case, rounded to 1 decimal.</summary>
    public static decimal AverageTokens(IEnumerable<CaseResult> cases) =>
        cases.Any() ? Math.Round((decimal)cases.Sum(c => c.Tokens) / cases.Count(), 1) : 0;

    public const string DifferentSets = "The two runs didn't use the same test cases, so they can't be compared.";
    public static string Drop(decimal before, decimal after) => $"The pass rate fell from {Percent(before)} to {Percent(after)}.";
    public static string CriticalBroken(string id) => $"Critical case {id} passed before and fails now.";
    public static string CategoryDrop(Category category, decimal before, decimal after) => $"{category}: the pass rate fell from {Percent(before)} to {Percent(after)}.";
    public static string CostRise(decimal before, decimal after) =>
        string.Create(CultureInfo.InvariantCulture, $"Tokens per case rose from {before:0.#} to {after:0.#}.");

    private static string Percent(decimal rate) => string.Create(CultureInfo.InvariantCulture, $"{rate * 100:0.##}%");
}
