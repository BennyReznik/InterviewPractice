public int[] RunningSum(int[] nums)
{
    var result = (int[])nums.Clone();
    for (int i = 1; i < nums.Length; i++) result[i] = nums[i] + nums[i - 1];
    return result;
}
