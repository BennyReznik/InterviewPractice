public static class TaskTests
{
    public static GateResult Run(EvalRun current, EvalRun candidate, GateRules rules) => new ReleaseGate(rules).Check(current, candidate);
}
