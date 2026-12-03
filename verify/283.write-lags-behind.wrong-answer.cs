public void MoveZeroes(int[] nums)
{
    int write = 0;
    for (int i = 0; i < nums.Length; i++)
    {
        if (nums[i] != 0 && i > write)
        {
            if (nums[write] == 0)
            {
                nums[write] = nums[i];
                nums[i] = 0;
            }
            write++;
        }
    }
}
