function minSubArrayLen(target, nums) {
    const total = [0];
    for (let i = 0; i < nums.length; i++) total.push(total[i] + nums[i]);
    let shortest = Infinity;
    for (let start = 0; start < nums.length; start++) {
        let left = start + 1, right = nums.length + 1;
        while (left < right) {
            const mid = Math.floor((left + right) / 2);
            if (total[mid] - total[start] >= target) right = mid;
            else left = mid + 1;
        }
        if (left <= nums.length) shortest = Math.min(shortest, left - start);
    }
    return shortest === Infinity ? 0 : shortest;
}
