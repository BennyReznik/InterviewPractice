public static class TaskTests
{
    public static GuardResult Run(string reply, GuardContext context) => new ReplyGuard().Check(reply, context);
}
