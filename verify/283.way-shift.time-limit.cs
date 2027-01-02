public void MoveZeroes(int[] nums)
{
    int end = nums.Length, i = 0;
    while (i < end)
    {
        if (nums[i] != 0)
        {
            i++;
            continue;
        }
        for (int j = i; j < end - 1; j++) nums[j] = nums[j + 1];
        end--;
        nums[end] = 0;
    }
}
