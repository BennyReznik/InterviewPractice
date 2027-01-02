function moveZeroes(nums) {
    const moved = nums.filter(num => num !== 0);
    for (let i = 0; i < nums.length; i++) nums[i] = i < moved.length ? moved[i] : 0;
}
