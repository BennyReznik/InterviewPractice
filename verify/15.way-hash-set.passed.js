function threeSum(nums) {
    nums.sort((a, b) => a - b);
    const found = new Map();
    for (let i = 0; i < nums.length; i++) {
        if (nums[i] > 0) break;
        if (i > 0 && nums[i] === nums[i - 1]) continue;
        const seen = new Set();
        for (let j = i + 1; j < nums.length; j++) {
            const third = -nums[i] - nums[j];
            if (seen.has(third)) found.set(nums[i] + ',' + third, [nums[i], third, nums[j]]);
            seen.add(nums[j]);
        }
    }
    return [...found.values()];
}
