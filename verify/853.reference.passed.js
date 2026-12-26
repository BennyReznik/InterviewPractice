function carFleet(target, position, speed) {
    const cars = position.map((p, i) => [p, (target - p) / speed[i]]);
    cars.sort((a, b) => b[0] - a[0]);
    const stack = [];
    for (const [, time] of cars) {
        if (stack.length === 0 || time > stack[stack.length - 1]) stack.push(time);
    }
    return stack.length;
}
