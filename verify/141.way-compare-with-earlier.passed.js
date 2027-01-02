function hasCycle(head) {
    let steps = 0;
    for (let node = head; node !== null; node = node.next) {
        let earlier = head;
        for (let i = 0; i < steps; i++) {
            if (earlier === node) return true;
            earlier = earlier.next;
        }
        steps++;
    }
    return false;
}
