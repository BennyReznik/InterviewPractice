function findMaxLength(nums) {
    const first = new Map([[0, -1]]);
    let balance = 0, best = 0;
    for (let i = 0; i < nums.length; i++) {
        balance += nums[i] === 1 ? 1 : -1;
        if (first.has(balance)) best = Math.max(best, i - first.get(balance));
        else first.set(balance, i);
    }
    return best;
}
