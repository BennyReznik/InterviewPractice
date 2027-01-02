public int LongestConsecutive(int[] nums)
{
    int best = 0;
    foreach (int start in nums)
    {
        int length = 1;
        while (Array.IndexOf(nums, start + length) >= 0) length++;
        best = Math.Max(best, length);
    }
    return best;
}
