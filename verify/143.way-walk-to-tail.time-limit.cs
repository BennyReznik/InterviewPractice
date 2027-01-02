public void ReorderList(ListNode head)
{
    var node = head;
    while (node != null && node.next != null && node.next.next != null)
    {
        ListNode before = node, last = node.next;
        while (last.next != null)
        {
            before = last;
            last = last.next;
        }
        before.next = null;
        last.next = node.next;
        node.next = last;
        node = last.next;
    }
}
