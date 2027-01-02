function longestConsecutive(nums) {
    let best = 0;
    for (const start of nums) {
        let length = 1;
        while (nums.includes(start + length)) length++;
        best = Math.max(best, length);
    }
    return best;
}
