public int CarFleet(int target, int[] position, int[] speed)
{
    var cars = position.Select((p, i) => (Position: p, Time: (target - p) / (double)speed[i]))
        .OrderByDescending(c => c.Position);
    var stack = new Stack<double>();
    foreach (var car in cars)
        if (stack.Count == 0 || car.Time > stack.Peek()) stack.Push(car.Time);
    return stack.Count;
}
