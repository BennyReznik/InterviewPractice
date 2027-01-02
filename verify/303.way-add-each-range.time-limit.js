function rangeSums(nums, queries) {
    const answers = [];
    for (const [left, right] of queries) {
        let sum = 0;
        for (let i = left; i <= right; i++) sum += nums[i];
        answers.push(sum);
    }
    return answers;
}
