public bool IsValid(string s)
{
    var stack = new Stack<char>();
    foreach (char c in s)
    {
        if (c == '(' || c == '[' || c == '{') { stack.Push(c); continue; }
        char open = c == ')' ? '(' : c == ']' ? '[' : '{';
        if (stack.Pop() != open) return false;
    }
    return stack.Count == 0;
}
