function isPalindrome(s) {
    const isLetterOrDigit = c => /[a-z0-9]/i.test(c);
    let left = 0, right = s.length - 1;
    while (left < right) {
        if (!isLetterOrDigit(s[left])) left++;
        else if (!isLetterOrDigit(s[right])) right--;
        else {
            if (s[left].toLowerCase() !== s[right].toLowerCase()) return false;
            left++;
            right--;
        }
    }
    return true;
}
