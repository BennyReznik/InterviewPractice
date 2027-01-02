public IList<IList<string>> GroupAnagrams(string[] strs)
{
    var groups = new Dictionary<string, IList<string>>();
    foreach (string word in strs)
    {
        var count = new int[26];
        foreach (char c in word) count[c - 'a']++;
        string key = string.Join(",", count);
        if (!groups.ContainsKey(key)) groups[key] = new List<string>();
        groups[key].Add(word);
    }
    return groups.Values.ToList();
}
