public int FindMaxLength(int[] nums)
{
    int best = 0;
    for (int i = 0; i < nums.Length; i++)
    {
        int balance = 0;
        for (int j = i; j < nums.Length; j++)
        {
            balance += nums[j] == 1 ? 1 : -1;
            if (balance == 0) best = Math.Max(best, j - i + 1);
        }
    }
    return best;
}
