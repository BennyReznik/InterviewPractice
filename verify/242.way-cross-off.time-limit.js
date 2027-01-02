function isAnagram(s, t) {
    if (s.length !== t.length) return false;
    const crossed = new Array(t.length).fill(false);
    for (const c of s) {
        let i = 0;
        while (i < t.length && (crossed[i] || t[i] !== c)) i++;
        if (i === t.length) return false;
        crossed[i] = true;
    }
    return true;
}
