public enum Category { Billing, Delivery, Account, Other }

/// <summary>One case of one eval run. Critical: a case that must never break, such as a locked-out customer.
/// Tokens: what the feature used for this case, a stand-in for its cost.</summary>
public record CaseResult(string Id, Category Category, bool Passed, bool Critical, int Tokens);

/// <summary>A whole test set, run with one version of the prompt.</summary>
public record EvalRun(string Prompt, List<CaseResult> Cases);

/// <summary>MaxDrop and MaxCategoryDrop: how far a pass rate may fall, such as 0.05 for 5 points.
/// MaxCostRise: how much more tokens per case may cost, such as 0.2 for 20%.</summary>
public record GateRules(decimal MaxDrop, decimal MaxCategoryDrop, decimal MaxCostRise);

public record GateResult(bool Ship, List<string> Reasons);
