public int EvalRPN(string[] tokens)
{
    var stack = new Stack<int>();
    foreach (string t in tokens)
    {
        if (t is "+" or "-" or "*" or "/")
        {
            int b = stack.Pop(), a = stack.Pop();
            stack.Push(t switch { "+" => a + b, "-" => a - b, "*" => a * b, _ => a / b });
        }
        else stack.Push(int.Parse(t));
    }
    return stack.Pop();
}
