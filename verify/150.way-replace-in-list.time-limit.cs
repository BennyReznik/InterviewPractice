public int EvalRPN(string[] tokens)
{
    var list = tokens.ToList();
    while (list.Count > 1)
    {
        int i = list.FindIndex(t => t is "+" or "-" or "*" or "/");
        int a = int.Parse(list[i - 2]), b = int.Parse(list[i - 1]);
        int result = list[i] switch { "+" => a + b, "-" => a - b, "*" => a * b, _ => a / b };
        list = list.Take(i - 2).Append(result.ToString()).Concat(list.Skip(i + 1)).ToList();
    }
    return int.Parse(list[0]);
}
