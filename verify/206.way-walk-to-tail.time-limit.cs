public ListNode ReverseList(ListNode head)
{
    var dummy = new ListNode();
    var tail = dummy;
    while (head != null)
    {
        ListNode before = null, last = head;
        while (last.next != null)
        {
            before = last;
            last = last.next;
        }
        if (before == null) head = null;
        else before.next = null;
        tail.next = last;
        tail = last;
    }
    return dummy.next;
}
