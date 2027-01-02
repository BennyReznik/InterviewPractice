public int[] TwoSum(int[] nums, int target)
{
    int[] order = Enumerable.Range(0, nums.Length).OrderBy(i => nums[i]).ToArray();
    int left = 0, right = nums.Length - 1;
    while (left < right)
    {
        int sum = nums[order[left]] + nums[order[right]];
        if (sum == target) return new[] { order[left], order[right] };
        if (sum < target) left++;
        else right--;
    }
    return null;
}
