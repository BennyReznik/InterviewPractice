function lengthOfLongestSubstring(s) {
    let best = 0;
    for (let start = 0; start < s.length; start++)
        for (let end = start; end < s.length; end++)
            if (allDifferent(s, start, end)) best = Math.max(best, end - start + 1);
    return best;
}

function allDifferent(s, start, end) {
    const seen = new Set();
    for (let i = start; i <= end; i++) {
        if (seen.has(s[i])) return false;
        seen.add(s[i]);
    }
    return true;
}
