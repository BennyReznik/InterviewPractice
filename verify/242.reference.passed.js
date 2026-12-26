function isAnagram(s, t) {
    if (s.length !== t.length) return false;
    const counts = new Map();
    for (const c of s) counts.set(c, (counts.get(c) ?? 0) + 1);
    for (const c of t) {
        if (!counts.get(c)) return false;
        counts.set(c, counts.get(c) - 1);
    }
    return true;
}
