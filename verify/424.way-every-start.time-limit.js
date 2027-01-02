function characterReplacement(s, k) {
    let best = 0;
    for (let start = 0; start < s.length; start++) {
        const count = {};
        let most = 0;
        for (let end = start; end < s.length; end++) {
            count[s[end]] = (count[s[end]] ?? 0) + 1;
            most = Math.max(most, count[s[end]]);
            if (end - start + 1 - most > k) break;
            best = Math.max(best, end - start + 1);
        }
    }
    return best;
}
