function longestConsecutive(nums) {
    if (nums.length === 0) return 0;
    nums.sort((a, b) => a - b);
    let best = 1, length = 1;
    for (let i = 1; i < nums.length; i++) {
        if (nums[i] === nums[i - 1]) continue;
        length = nums[i] === nums[i - 1] + 1 ? length + 1 : 1;
        best = Math.max(best, length);
    }
    return best;
}
