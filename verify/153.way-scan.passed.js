function findMin(nums) {
    let min = nums[0];
    for (const num of nums) min = Math.min(min, num);
    return min;
}
