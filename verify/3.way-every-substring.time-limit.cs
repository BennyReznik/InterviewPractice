public int LengthOfLongestSubstring(string s)
{
    int best = 0;
    for (int start = 0; start < s.Length; start++)
        for (int end = start; end < s.Length; end++)
            if (AllDifferent(s, start, end)) best = Math.Max(best, end - start + 1);
    return best;
}

bool AllDifferent(string s, int start, int end)
{
    var seen = new HashSet<char>();
    for (int i = start; i <= end; i++)
        if (!seen.Add(s[i])) return false;
    return true;
}
