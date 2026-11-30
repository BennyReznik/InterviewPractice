public int FindMaxLength(int[] nums)
{
    var first = new Dictionary<int, int> { [0] = -1 };
    int balance = 0, best = 0;
    for (int i = 0; i < nums.Length; i++)
    {
        balance += nums[i] == 1 ? 1 : -1;
        if (first.TryGetValue(balance, out int j)) best = Math.Max(best, i - j);
        else first[balance] = i;
    }
    return best;
}
