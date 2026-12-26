function characterReplacement(s, k) {
    const count = {};
    let left = 0, most = 0, best = 0;
    for (let right = 0; right < s.length; right++) {
        count[s[right]] = (count[s[right]] ?? 0) + 1;
        most = Math.max(most, count[s[right]]);
        while (right - left + 1 - most > k) {
            count[s[left]]--;
            left++;
        }
        best = Math.max(best, right - left + 1);
    }
    return best;
}
