public int FindMaxLength(int[] nums)
{
    int best = 0;
    for (int start = 0; start < nums.Length; start++)
    {
        int balance = 0;
        for (int end = start; end < nums.Length; end++)
        {
            balance += nums[end] == 1 ? 1 : -1;
            if (balance == 0) best = Math.Max(best, end - start + 1);
        }
    }
    return best;
}
