public double FindMaxAverage(int[] nums, int k)
{
    double best = double.MinValue;
    for (int start = 0; start + k <= nums.Length; start++)
    {
        int sum = 0;
        for (int i = start; i < start + k; i++) sum += nums[i];
        best = Math.Max(best, sum);
    }
    return best / k;
}
