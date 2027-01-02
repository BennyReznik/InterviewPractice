public bool IsPalindrome(string s)
{
    char[] clean = s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray();
    return clean.SequenceEqual(clean.Reverse());
}
