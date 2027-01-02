function hasCycle(head) {
    const seen = new Set();
    for (let node = head; node !== null; node = node.next) {
        if (seen.has(node)) return true;
        seen.add(node);
    }
    return false;
}
