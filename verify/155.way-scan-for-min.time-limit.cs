public class MinStack
{
    readonly List<int> stack = new();

    public void Push(int val) => stack.Add(val);
    public void Pop() => stack.RemoveAt(stack.Count - 1);
    public int Top() => stack[stack.Count - 1];

    public int GetMin()
    {
        int min = int.MaxValue;
        foreach (int value in stack) min = Math.Min(min, value);
        return min;
    }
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
