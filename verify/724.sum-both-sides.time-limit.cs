public int PivotIndex(int[] nums)
{
    for (int i = 0; i < nums.Length; i++)
    {
        int left = 0, right = 0;
        for (int j = 0; j < i; j++) left += nums[j];
        for (int j = i + 1; j < nums.Length; j++) right += nums[j];
        if (left == right) return i;
    }
    return -1;
}
