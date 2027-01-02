function moveZeroes(nums) {
    let end = nums.length, i = 0;
    while (i < end) {
        if (nums[i] !== 0) {
            i++;
            continue;
        }
        for (let j = i; j < end - 1; j++) nums[j] = nums[j + 1];
        end--;
        nums[end] = 0;
    }
}
