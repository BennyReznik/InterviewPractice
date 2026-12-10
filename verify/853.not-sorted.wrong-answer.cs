public int CarFleet(int target, int[] position, int[] speed)
{
    var stack = new Stack<double>();
    for (int i = 0; i < position.Length; i++)
    {
        double time = (target - position[i]) / (double)speed[i];
        if (stack.Count == 0 || time > stack.Peek()) stack.Push(time);
    }
    return stack.Count;
}
