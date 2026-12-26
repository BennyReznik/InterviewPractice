function moveZeroes(nums) {
    nums = [...nums.filter(x => x !== 0), ...nums.filter(x => x === 0)];
    return nums;
}
