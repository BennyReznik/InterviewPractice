function productExceptSelf(nums) {
    const answer = new Int32Array(nums.length).fill(1);
    for (let i = 0, left = 1; i < nums.length; i++) {
        answer[i] = left;
        left *= nums[i];
    }
    for (let i = nums.length - 1, right = 1; i >= 0; i--) {
        answer[i] *= right;
        right *= nums[i];
    }
    return answer;
}
