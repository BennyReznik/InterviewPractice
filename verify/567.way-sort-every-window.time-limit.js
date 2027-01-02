function checkInclusion(s1, s2) {
    const sorted = s => [...s].sort().join('');
    const wanted = sorted(s1);
    for (let i = 0; i + s1.length <= s2.length; i++)
        if (sorted(s2.slice(i, i + s1.length)) === wanted) return true;
    return false;
}
