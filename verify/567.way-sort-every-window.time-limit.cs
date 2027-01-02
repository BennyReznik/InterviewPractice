public bool CheckInclusion(string s1, string s2)
{
    string sorted = Sorted(s1);
    for (int i = 0; i + s1.Length <= s2.Length; i++)
        if (Sorted(s2.Substring(i, s1.Length)) == sorted) return true;
    return false;
}

string Sorted(string s)
{
    char[] letters = s.ToCharArray();
    Array.Sort(letters);
    return new string(letters);
}
