public int LongestConsecutive(int[] nums)
{
    if (nums.Length == 0) return 0;
    Array.Sort(nums);
    int best = 1, length = 1;
    for (int i = 1; i < nums.Length; i++)
    {
        if (nums[i] == nums[i - 1]) continue;
        length = nums[i] == nums[i - 1] + 1 ? length + 1 : 1;
        best = Math.Max(best, length);
    }
    return best;
}
