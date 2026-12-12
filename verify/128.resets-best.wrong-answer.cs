public int LongestConsecutive(int[] nums)
{
    var set = new HashSet<int>(nums);
    int longest = 0;
    foreach (int num in set)
    {
        if (set.Contains(num - 1)) continue;
        longest = 0; // forgets the runs counted before this one
        for (int current = num; set.Contains(current); current++) longest++;
    }
    return longest;
}
