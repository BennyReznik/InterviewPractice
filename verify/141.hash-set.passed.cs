public bool HasCycle(ListNode head)
{
    var seen = new HashSet<ListNode>();
    for (var node = head; node != null; node = node.next)
        if (!seen.Add(node)) return true;
    return false;
}
