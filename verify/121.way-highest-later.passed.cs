public int MaxProfit(int[] prices)
{
    var highest = new int[prices.Length + 1];
    for (int i = prices.Length - 1; i >= 0; i--) highest[i] = Math.Max(prices[i], highest[i + 1]);
    int best = 0;
    for (int i = 0; i < prices.Length; i++) best = Math.Max(best, highest[i] - prices[i]);
    return best;
}
