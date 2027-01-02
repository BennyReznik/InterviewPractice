public int MinSubArrayLen(int target, int[] nums)
{
    var total = new int[nums.Length + 1];
    for (int i = 0; i < nums.Length; i++) total[i + 1] = total[i] + nums[i];
    int shortest = int.MaxValue;
    for (int start = 0; start < nums.Length; start++)
    {
        int left = start + 1, right = nums.Length + 1;
        while (left < right)
        {
            int mid = left + (right - left) / 2;
            if (total[mid] - total[start] >= target) right = mid;
            else left = mid + 1;
        }
        if (left <= nums.Length) shortest = Math.Min(shortest, left - start);
    }
    return shortest == int.MaxValue ? 0 : shortest;
}
