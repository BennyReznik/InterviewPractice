public int SubarraySum(int[] nums, int k)
{
    int left = 0, sum = 0, count = 0;
    for (int right = 0; right < nums.Length; right++)
    {
        sum += nums[right];
        while (sum > k && left <= right) sum -= nums[left++];
        if (sum == k) count++;
    }
    return count;
}
