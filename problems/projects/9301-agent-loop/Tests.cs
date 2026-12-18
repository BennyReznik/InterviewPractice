public record TestTool(string Name, bool NeedsApproval, string Result, string Error);
public record AgentLog(AgentStatus Status, string Answer, List<string> Ran, List<string> Asked, List<string> ToolResults);

public static class TaskTests
{
    public static AgentLog Run(string question, ModelTurn[] turns, TestTool[] tools, string[] approved, AgentOptions options)
    {
        var ran = new List<string>();
        var asked = new List<string>();
        var model = new ScriptedModel(question, turns, options.MaxSteps);
        var result = new AgentRunner(model, tools.Select(t => (ITool)new Fake(t, ran)).ToList(), new Approver(approved ?? [], asked), options).Run(question);
        return new(result.Status, result.Answer, ran, asked, model.ToolResults);
    }

    class Fake(TestTool tool, List<string> ran) : ITool
    {
        public string Name => tool.Name;
        public bool NeedsApproval => tool.NeedsApproval;

        public string Run(string arguments)
        {
            ran.Add($"{tool.Name} {arguments}");
            return tool.Error is null ? tool.Result : throw new InvalidOperationException(tool.Error);
        }
    }

    class Approver(string[] approved, List<string> asked) : IApprover
    {
        public bool Approve(ToolCall call)
        {
            asked.Add(call.Id);
            return approved.Contains(call.Id);
        }
    }

    class ScriptedModel(string question, ModelTurn[] turns, int maxSteps) : IChatModel
    {
        private List<Message> _last;
        private int _calls;
        public List<string> ToolResults { get; } = [];

        public ModelTurn Complete(List<Message> messages)
        {
            if (_calls == maxSteps) throw new InvalidOperationException($"The model was called more than {maxSteps} times (MaxSteps).");
            if (_calls == turns.Length) throw new InvalidOperationException("The model was called again after it answered.");
            if (_last is null) Check(messages.Count == 2 && messages[0] == AgentText.Start(question)[0] && messages[1] == AgentText.Start(question)[1],
                "The first call should send the messages of AgentText.Start.");
            else
            {
                var turn = turns[_calls - 1];
                Check(messages.Count == _last.Count + 1 + turn.Calls.Count && messages.Take(_last.Count).SequenceEqual(_last),
                    "The next call should send the messages of the last call, the model's turn, and one tool message for each call.");
                var said = messages[_last.Count];
                Check(said.Role == Role.Assistant && said.Text == turn.Text && said.Calls?.Select(c => c.Id).SequenceEqual(turn.Calls.Select(c => c.Id)) == true,
                    "After the last call's messages, add the model's turn as an Assistant message, with its text and its calls.");
                for (int i = 0; i < turn.Calls.Count; i++)
                {
                    var result = messages[_last.Count + 1 + i];
                    Check(result.Role == Role.Tool && result.ToolCallId == turn.Calls[i].Id && result.Text is not null,
                        $"Message {_last.Count + 2 + i} should be the Tool result of call {turn.Calls[i].Id}, in the order of the calls.");
                    ToolResults.Add($"{result.ToolCallId}: {result.Text}");
                }
            }
            _last = messages.ToList();
            return turns[_calls++];
        }

        static void Check(bool ok, string problem)
        {
            if (!ok) throw new InvalidOperationException(problem);
        }
    }
}
