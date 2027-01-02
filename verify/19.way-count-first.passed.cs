public ListNode RemoveNthFromEnd(ListNode head, int n)
{
    int length = 0;
    for (var node = head; node != null; node = node.next) length++;
    var dummy = new ListNode(0, head);
    var before = dummy;
    for (int i = 0; i < length - n; i++) before = before.next;
    before.next = before.next.next;
    return dummy.next;
}
