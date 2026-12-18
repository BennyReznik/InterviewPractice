/// <summary>One example in the test set: a real message, and what a person said the right ticket is.</summary>
public record EvalCase(string Id, string Text, Category Category, int Priority);

public record CategoryScore(Category Category, int Total, int Passed);

/// <summary>PassRate: Passed / Total, rounded to 4 decimals. Errors: cases where the feature threw or returned null.
/// Failed: the ids of the cases that didn't pass, in the test set's order. Categories: by the expected category.</summary>
public record EvalReport(int Total, int Passed, decimal PassRate, int Errors, List<string> Failed, List<CategoryScore> Categories);
