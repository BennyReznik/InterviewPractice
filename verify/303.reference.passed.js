function rangeSums(nums, queries) {
    const prefix = [0];
    for (let i = 0; i < nums.length; i++) prefix.push(prefix[i] + nums[i]);
    const answers = [];
    for (const [left, right] of queries) answers.push(prefix[right + 1] - prefix[left]);
    return answers;
}
