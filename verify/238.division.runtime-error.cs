public int[] ProductExceptSelf(int[] nums)
{
    int total = 1;
    foreach (int x in nums) total *= x;
    var answer = new int[nums.Length];
    for (int i = 0; i < nums.Length; i++) answer[i] = total / nums[i];
    return answer;
}
