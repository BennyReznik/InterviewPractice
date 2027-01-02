public int[] ProductExceptSelf(int[] nums)
{
    var answer = new int[nums.Length];
    for (int i = 0; i < nums.Length; i++)
    {
        answer[i] = 1;
        for (int j = 0; j < nums.Length; j++)
            if (j != i) answer[i] *= nums[j];
    }
    return answer;
}
