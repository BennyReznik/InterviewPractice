public IList<IList<int>> ThreeSum(int[] nums)
{
    Array.Sort(nums);
    var found = new HashSet<(int, int, int)>();
    for (int i = 0; i < nums.Length; i++)
    {
        if (nums[i] > 0) break;
        if (i > 0 && nums[i] == nums[i - 1]) continue;
        var seen = new HashSet<int>();
        for (int j = i + 1; j < nums.Length; j++)
        {
            int third = -nums[i] - nums[j];
            if (seen.Contains(third)) found.Add((nums[i], third, nums[j]));
            seen.Add(nums[j]);
        }
    }
    return found.Select(t => (IList<int>)new List<int> { t.Item1, t.Item2, t.Item3 }).ToList();
}
