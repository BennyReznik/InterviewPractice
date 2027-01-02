function findMaxLength(nums) {
    let best = 0;
    for (let start = 0; start < nums.length; start++) {
        let balance = 0;
        for (let end = start; end < nums.length; end++) {
            balance += nums[end] === 1 ? 1 : -1;
            if (balance === 0) best = Math.max(best, end - start + 1);
        }
    }
    return best;
}
