public bool SearchMatrix(int[][] matrix, int target)
{
    int rows = matrix.Length, cols = matrix[0].Length;
    int left = 0, right = rows * cols - 1;
    while (left <= right)
    {
        int mid = (left + right) / 2;
        int value = matrix[mid / rows][mid % rows];
        if (value == target) return true;
        if (value < target) left = mid + 1;
        else right = mid - 1;
    }
    return false;
}
