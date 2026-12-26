function searchMatrix(matrix, target) {
    const cols = matrix[0].length;
    let left = 0, right = matrix.length * cols - 1;
    while (left <= right) {
        const mid = Math.floor((left + right) / 2);
        const value = matrix[mid / cols][mid % cols];
        if (value === target) return true;
        if (value < target) left = mid + 1;
        else right = mid - 1;
    }
    return false;
}
