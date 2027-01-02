public bool IsAnagram(string s, string t)
{
    char[] a = s.ToCharArray(), b = t.ToCharArray();
    Array.Sort(a);
    Array.Sort(b);
    return a.SequenceEqual(b);
}
