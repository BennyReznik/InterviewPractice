function reorderList(head) {
    let node = head;
    while (node !== null && node.next !== null && node.next.next !== null) {
        let before = node, last = node.next;
        while (last.next !== null) {
            before = last;
            last = last.next;
        }
        before.next = null;
        last.next = node.next;
        node.next = last;
        node = last.next;
    }
}
