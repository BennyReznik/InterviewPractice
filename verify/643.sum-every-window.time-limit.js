function findMaxAverage(nums, k) {
    let best = -Infinity;
    for (let i = 0; i + k <= nums.length; i++)
        best = Math.max(best, nums.slice(i, i + k).reduce((a, b) => a + b, 0));
    return best / k;
}
