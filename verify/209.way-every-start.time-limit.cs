public int MinSubArrayLen(int target, int[] nums)
{
    int shortest = int.MaxValue;
    for (int start = 0; start < nums.Length; start++)
    {
        int sum = 0;
        for (int end = start; end < nums.Length; end++)
        {
            sum += nums[end];
            if (sum < target) continue;
            shortest = Math.Min(shortest, end - start + 1);
            break;
        }
    }
    return shortest == int.MaxValue ? 0 : shortest;
}
