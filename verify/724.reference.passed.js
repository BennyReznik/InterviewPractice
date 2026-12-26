function pivotIndex(nums) {
    let total = 0, left = 0;
    for (const num of nums) total += num;
    for (let i = 0; i < nums.length; i++) {
        if (left === total - left - nums[i]) return i;
        left += nums[i];
    }
    return -1;
}
