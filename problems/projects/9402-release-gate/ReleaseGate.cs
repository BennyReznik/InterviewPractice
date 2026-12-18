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
        throw new NotImplementedException();
    }
}
