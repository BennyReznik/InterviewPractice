public bool SearchMatrix(int[][] matrix, int target)
{
    int top = 0, bottom = matrix.Length - 1;
    while (top < bottom)
    {
        int mid = (top + bottom + 1) / 2;
        if (matrix[mid][0] <= target) top = mid;
        else bottom = mid - 1;
    }
    var row = matrix[top];
    int left = 0, right = row.Length - 1;
    while (left <= right)
    {
        int mid = (left + right) / 2;
        if (row[mid] == target) return true;
        if (row[mid] < target) left = mid + 1;
        else right = mid - 1;
    }
    return false;
}
