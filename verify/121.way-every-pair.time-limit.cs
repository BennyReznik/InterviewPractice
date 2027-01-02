public int MaxProfit(int[] prices)
{
    int best = 0;
    for (int buy = 0; buy < prices.Length; buy++)
        for (int sell = buy + 1; sell < prices.Length; sell++)
            best = Math.Max(best, prices[sell] - prices[buy]);
    return best;
}
