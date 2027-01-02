function removeNthFromEnd(head, n) {
    const nodes = [];
    for (let node = head; node !== null; node = node.next) nodes.push(node);
    const index = nodes.length - n;
    if (index === 0) return head.next;
    nodes[index - 1].next = nodes[index].next;
    return head;
}
