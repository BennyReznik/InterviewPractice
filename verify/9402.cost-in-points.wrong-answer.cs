public class ReleaseGate
{
    private readonly GateRules _rules;

    public ReleaseGate(GateRules rules)
    {
        _rules = rules;
    }

    /// <summary>Compares a new prompt's eval run with the one in production, and says whether it may ship.</summary>
    public GateResult Check(EvalRun current, EvalRun candidate)
    {
        if (!current.Cases.Select(c => c.Id).ToHashSet().SetEquals(candidate.Cases.Select(c => c.Id)))
            return new(false, [GateText.DifferentSets]);

        var reasons = new List<string>();
        decimal before = GateText.Rate(current.Cases), after = GateText.Rate(candidate.Cases);
        if (before - after > _rules.MaxDrop) reasons.Add(GateText.Drop(before, after));

        var now = candidate.Cases.ToDictionary(c => c.Id);
        foreach (var c in current.Cases)
            if (c.Critical && c.Passed && !now[c.Id].Passed) reasons.Add(GateText.CriticalBroken(c.Id));

        foreach (var category in Enum.GetValues<Category>())
        {
            var was = current.Cases.Where(c => c.Category == category).ToList();
            if (was.Count == 0) continue;
            decimal rateBefore = GateText.Rate(was), rateAfter = GateText.Rate(candidate.Cases.Where(c => c.Category == category));
            if (rateBefore - rateAfter > _rules.MaxCategoryDrop) reasons.Add(GateText.CategoryDrop(category, rateBefore, rateAfter));
        }

        decimal costBefore = GateText.AverageTokens(current.Cases), costAfter = GateText.AverageTokens(candidate.Cases);
        if (costAfter > costBefore + _rules.MaxCostRise * 100 + 1) reasons.Add(GateText.CostRise(costBefore, costAfter));
        return new(reasons.Count == 0, reasons);
    }
}
