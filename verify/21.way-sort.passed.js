function mergeTwoLists(list1, list2) {
    const nodes = [];
    for (let node = list1; node !== null; node = node.next) nodes.push(node);
    for (let node = list2; node !== null; node = node.next) nodes.push(node);
    nodes.sort((a, b) => a.val - b.val);
    const dummy = new ListNode();
    let tail = dummy;
    for (const node of nodes) {
        tail.next = node;
        tail = node;
    }
    tail.next = null;
    return dummy.next;
}
