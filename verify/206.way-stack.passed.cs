public ListNode ReverseList(ListNode head)
{
    var stack = new Stack<ListNode>();
    for (var node = head; node != null; node = node.next) stack.Push(node);
    var dummy = new ListNode();
    var tail = dummy;
    while (stack.Count > 0)
    {
        tail.next = stack.Pop();
        tail = tail.next;
    }
    tail.next = null;
    return dummy.next;
}
