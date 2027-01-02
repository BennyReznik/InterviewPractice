function reverseList(head) {
    const stack = [];
    for (let node = head; node !== null; node = node.next) stack.push(node);
    const dummy = new ListNode();
    let tail = dummy;
    while (stack.length > 0) {
        tail.next = stack.pop();
        tail = tail.next;
    }
    tail.next = null;
    return dummy.next;
}
