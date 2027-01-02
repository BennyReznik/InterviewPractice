function twoSum(numbers, target) {
    for (let i = 0; i < numbers.length; i++) {
        let left = i + 1, right = numbers.length - 1;
        while (left <= right) {
            const mid = Math.floor((left + right) / 2);
            const sum = numbers[i] + numbers[mid];
            if (sum === target) return [i + 1, mid + 1];
            if (sum < target) left = mid + 1;
            else right = mid - 1;
        }
    }
}
