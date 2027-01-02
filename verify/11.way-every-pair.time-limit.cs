public int MaxArea(int[] height)
{
    int best = 0;
    for (int i = 0; i < height.Length; i++)
        for (int j = i + 1; j < height.Length; j++)
            best = Math.Max(best, (j - i) * Math.Min(height[i], height[j]));
    return best;
}
