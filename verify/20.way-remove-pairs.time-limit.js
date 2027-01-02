function isValid(s) {
    while (true) {
        const next = s.replaceAll('()', '').replaceAll('[]', '').replaceAll('{}', '');
        if (next.length === s.length) return s.length === 0;
        s = next;
    }
}
