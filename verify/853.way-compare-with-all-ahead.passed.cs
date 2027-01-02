public int CarFleet(int target, int[] position, int[] speed)
{
    int fleets = 0;
    for (int i = 0; i < position.Length; i++)
    {
        double time = (double)(target - position[i]) / speed[i];
        bool leads = true;
        for (int j = 0; j < position.Length; j++)
        {
            double other = (double)(target - position[j]) / speed[j];
            if (position[j] > position[i] && other >= time) leads = false;
        }
        if (leads) fleets++;
    }
    return fleets;
}
