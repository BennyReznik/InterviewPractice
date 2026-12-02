public int MinSubArrayLen(int target, int[] nums)
{
    int shortest = 0, sum = 0, left = 0;
    for (int right = 0; right < nums.Length; right++)
    {
        sum += nums[right];
        while (sum > target) sum -= nums[left++];
        if (sum == target && (shortest == 0 || right - left + 1 < shortest)) shortest = right - left + 1;
    }
    return shortest;
}
