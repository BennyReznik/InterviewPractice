public bool IsValid(string s)
{
    while (true)
    {
        string next = s.Replace("()", "").Replace("[]", "").Replace("{}", "");
        if (next.Length == s.Length) return s.Length == 0;
        s = next;
    }
}
