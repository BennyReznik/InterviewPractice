public void MoveZeroes(int[] nums)
{
    var moved = new int[nums.Length];
    int write = 0;
    foreach (int num in nums)
        if (num != 0) moved[write++] = num;
    moved.CopyTo(nums, 0);
}
