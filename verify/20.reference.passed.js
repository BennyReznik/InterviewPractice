function isValid(s) {
    const opens = { ')': '(', ']': '[', '}': '{' };
    const stack = [];
    for (const c of s) {
        if (!(c in opens)) stack.push(c);
        else if (stack.pop() !== opens[c]) return false;
    }
    return stack.length === 0;
}
