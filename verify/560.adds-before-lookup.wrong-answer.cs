public int SubarraySum(int[] nums, int k)
{
    var seen = new Dictionary<int, int> { [0] = 1 };
    int sum = 0, count = 0;
    foreach (int x in nums)
    {
        sum += x;
        seen[sum] = seen.GetValueOrDefault(sum) + 1;
        count += seen.GetValueOrDefault(sum - k);
    }
    return count;
}
