public ListNode ReverseList(ListNode head)
{
    ListNode newHead = null, newTail = null;
    while (head != null)
    {
        // Take the last node off the list each time.
        ListNode before = null, last = head;
        while (last.next != null) { before = last; last = last.next; }
        if (before == null) head = null; else before.next = null;
        if (newHead == null) newHead = last; else newTail.next = last;
        newTail = last;
    }
    return newHead;
}
