// Moves mid halfway towards the original edges instead of shrinking the range, so after a step right and a
// step left it can bounce between the same two places (3 and 6 for target 4 in 0..9) until it gives up.
public int Search(int[] nums, int target)
{
    int left = 0, right = nums.Length;
    int mid = (right - left) / 2;
    for (int tries = 0; tries < nums.Length; tries++)
    {
        if (nums[mid] == target) return mid;
        if (nums[mid] < target) mid = (right - mid) / 2 + mid;
        else mid = (mid - left) / 2 + left;
    }
    return -1;
}
