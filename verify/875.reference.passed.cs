public int MinEatingSpeed(int[] piles, int h)
{
    int low = 1, high = piles.Max();
    while (low < high)
    {
        int speed = low + (high - low) / 2;
        long hours = 0;
        foreach (int pile in piles) hours += (pile + (long)speed - 1) / speed;
        if (hours <= h) high = speed;
        else low = speed + 1;
    }
    return low;
}
