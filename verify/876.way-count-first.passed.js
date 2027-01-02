function middleNode(head) {
    let count = 0;
    for (let node = head; node !== null; node = node.next) count++;
    let middle = head;
    for (let i = 0; i < Math.floor(count / 2); i++) middle = middle.next;
    return middle;
}
