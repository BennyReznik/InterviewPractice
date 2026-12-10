public class MinStack
{
    readonly Stack<int> stack = new();
    int min = int.MaxValue;

    public void Push(int val) { stack.Push(val); min = Math.Min(min, val); }
    public void Pop() => stack.Pop();
    public int Top() => stack.Peek();
    public int GetMin() => min;
}

// Done for you: the tests call this. values[i] is used when ops[i] is "push".
public int[] Run(string[] ops, int[] values)
{
    var stack = new MinStack();
    var answers = new List<int>();
    for (int i = 0; i < ops.Length; i++)
    {
        if (ops[i] == "push") stack.Push(values[i]);
        else if (ops[i] == "pop") stack.Pop();
        else if (ops[i] == "top") answers.Add(stack.Top());
        else answers.Add(stack.GetMin());
    }
    return answers.ToArray();
}
