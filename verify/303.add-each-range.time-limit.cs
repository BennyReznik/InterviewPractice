public int[] RangeSums(int[] nums, int[][] queries)
{
    var answers = new int[queries.Length];
    for (int q = 0; q < queries.Length; q++)
        for (int i = queries[q][0]; i <= queries[q][1]; i++) answers[q] += nums[i];
    return answers;
}
