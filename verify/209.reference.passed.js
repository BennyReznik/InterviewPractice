function minSubArrayLen(target, nums) {
    let left = 0, sum = 0, shortest = Infinity;
    for (let right = 0; right < nums.length; right++) {
        sum += nums[right];
        while (sum >= target) {
            shortest = Math.min(shortest, right - left + 1);
            sum -= nums[left];
            left++;
        }
    }
    return shortest === Infinity ? 0 : shortest;
}
