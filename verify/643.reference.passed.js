function findMaxAverage(nums, k) {
    let sum = 0;
    for (let i = 0; i < k; i++) sum += nums[i];
    let best = sum;
    for (let right = k; right < nums.length; right++) {
        sum += nums[right] - nums[right - k];
        best = Math.max(best, sum);
    }
    return best / k;
}
