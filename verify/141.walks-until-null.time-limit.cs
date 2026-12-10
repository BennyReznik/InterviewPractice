public bool HasCycle(ListNode head)
{
    var node = head;
    while (node != null) node = node.next;
    return false;
}
