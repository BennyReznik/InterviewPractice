public bool SearchMatrix(int[][] matrix, int target)
{
    foreach (int[] row in matrix)
        foreach (int value in row)
            if (value == target) return true;
    return false;
}
