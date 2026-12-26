const twoSum = (nums, target) => {
    const seen = {};
    for (const [i, num] of nums.entries()) {
        if (target - num in seen) return new Set([seen[target - num], i]);
        seen[num] = i;
    }
};
