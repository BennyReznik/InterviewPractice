public ListNode RemoveNthFromEnd(ListNode head, int n)
{
    ListNode fast = head, slow = head;
    for (int i = 0; i < n; i++) fast = fast.next;
    while (fast.next != null)
    {
        fast = fast.next;
        slow = slow.next;
    }
    slow.next = slow.next.next;
    return head;
}
