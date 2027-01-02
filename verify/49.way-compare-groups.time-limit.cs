public IList<IList<string>> GroupAnagrams(string[] strs)
{
    var groups = new List<IList<string>>();
    foreach (string word in strs)
    {
        var group = groups.FirstOrDefault(g => SameLetters(g[0], word));
        if (group == null) groups.Add(new List<string> { word });
        else group.Add(word);
    }
    return groups;
}

bool SameLetters(string a, string b)
{
    return a.Order().SequenceEqual(b.Order());
}
