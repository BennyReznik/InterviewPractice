function maxProfit(prices) {
    const highest = new Array(prices.length + 1).fill(0);
    for (let i = prices.length - 1; i >= 0; i--) highest[i] = Math.max(prices[i], highest[i + 1]);
    let best = 0;
    for (let i = 0; i < prices.length; i++) best = Math.max(best, highest[i] - prices[i]);
    return best;
}
