function pivotIndex(nums) {
    for (let i = 0; i < nums.length; i++) {
        let left = 0, right = 0;
        for (let j = 0; j < i; j++) left += nums[j];
        for (let j = i + 1; j < nums.length; j++) right += nums[j];
        if (left === right) return i;
    }
    return -1;
}
