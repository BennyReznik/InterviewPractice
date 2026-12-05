public int MinEatingSpeed(int[] piles, int h)
{
    for (int speed = 1; ; speed++)
    {
        long hours = 0;
        foreach (int pile in piles) hours += (pile + (long)speed - 1) / speed;
        if (hours <= h) return speed;
    }
}
