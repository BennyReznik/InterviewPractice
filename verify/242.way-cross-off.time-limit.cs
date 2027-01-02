public bool IsAnagram(string s, string t)
{
    if (s.Length != t.Length) return false;
    var crossed = new bool[t.Length];
    foreach (char c in s)
    {
        int i = 0;
        while (i < t.Length && (crossed[i] || t[i] != c)) i++;
        if (i == t.Length) return false;
        crossed[i] = true;
    }
    return true;
}
