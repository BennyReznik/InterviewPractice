function groupAnagrams(strs) {
    const groups = [];
    for (const word of strs) {
        const group = groups.find(g => sameLetters(g[0], word));
        if (group === undefined) groups.push([word]);
        else group.push(word);
    }
    return groups;
}

function sameLetters(a, b) {
    return [...a].sort().join('') === [...b].sort().join('');
}
