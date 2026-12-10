public ListNode RemoveNthFromEnd(ListNode head, int n)
{
    var dummy = new ListNode(0, head);
    ListNode fast = dummy, slow = dummy;
    for (int i = 0; i < n; i++) fast = fast.next;
    while (fast != null)
    {
        fast = fast.next;
        slow = slow.next;
    }
    if (slow.next != null) slow.next = slow.next.next;
    return dummy.next;
}
