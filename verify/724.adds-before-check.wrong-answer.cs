public int PivotIndex(int[] nums)
{
    int total = 0, left = 0;
    foreach (int x in nums) total += x;
    for (int i = 0; i < nums.Length; i++)
    {
        left += nums[i];
        if (left == total - left - nums[i]) return i;
    }
    return -1;
}
