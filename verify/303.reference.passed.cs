public int[] RangeSums(int[] nums, int[][] queries)
{
    var prefix = new int[nums.Length + 1];
    for (int i = 0; i < nums.Length; i++) prefix[i + 1] = prefix[i] + nums[i];
    var answers = new int[queries.Length];
    for (int q = 0; q < queries.Length; q++) answers[q] = prefix[queries[q][1] + 1] - prefix[queries[q][0]];
    return answers;
}
