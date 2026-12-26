function checkInclusion(s1, s2) {
    if (s1.length > s2.length) return false;
    const letter = c => c.charCodeAt(0) - 'a'.charCodeAt(0);
    const need = new Array(26).fill(0), window = new Array(26).fill(0);
    for (const c of s1) need[letter(c)]++;
    for (let right = 0; right < s2.length; right++) {
        window[letter(s2[right])]++;
        if (right >= s1.length) window[letter(s2[right - s1.length])]--;
        if (right >= s1.length - 1 && need.every((count, i) => count === window[i])) return true;
    }
    return false;
}
