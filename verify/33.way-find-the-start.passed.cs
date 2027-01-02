public int Search(int[] nums, int target)
{
    int left = 0, right = nums.Length - 1;
    while (left < right)
    {
        int mid = left + (right - left) / 2;
        if (nums[mid] > nums[right]) left = mid + 1;
        else right = mid;
    }
    int start = left;
    left = 0;
    right = nums.Length - 1;
    while (left <= right)
    {
        int mid = left + (right - left) / 2;
        int real = (mid + start) % nums.Length;
        if (nums[real] == target) return real;
        if (nums[real] < target) left = mid + 1;
        else right = mid - 1;
    }
    return -1;
}
