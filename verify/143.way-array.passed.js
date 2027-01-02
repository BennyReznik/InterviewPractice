function reorderList(head) {
    const nodes = [];
    for (let node = head; node !== null; node = node.next) nodes.push(node);
    let left = 0, right = nodes.length - 1;
    while (left < right) {
        nodes[left].next = nodes[right];
        left++;
        if (left < right) nodes[right].next = nodes[left];
        right--;
    }
    nodes[Math.floor(nodes.length / 2)].next = null;
}
