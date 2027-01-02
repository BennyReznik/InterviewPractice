function search(nums, target) {
    let left = 0, right = nums.length - 1;
    while (left < right) {
        const mid = Math.floor((left + right) / 2);
        if (nums[mid] > nums[right]) left = mid + 1;
        else right = mid;
    }
    const start = left;
    left = 0;
    right = nums.length - 1;
    while (left <= right) {
        const mid = Math.floor((left + right) / 2);
        const real = (mid + start) % nums.length;
        if (nums[real] === target) return real;
        if (nums[real] < target) left = mid + 1;
        else right = mid - 1;
    }
    return -1;
}
