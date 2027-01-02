function reverseList(head) {
    const dummy = new ListNode();
    let tail = dummy;
    while (head !== null) {
        let before = null, last = head;
        while (last.next !== null) {
            before = last;
            last = last.next;
        }
        if (before === null) head = null;
        else before.next = null;
        tail.next = last;
        tail = last;
    }
    return dummy.next;
}
