public ListNode RemoveNthFromEnd(ListNode head, int n)
{
    var nodes = new List<ListNode>();
    for (var node = head; node != null; node = node.next) nodes.Add(node);
    int index = nodes.Count - n;
    if (index == 0) return head.next;
    nodes[index - 1].next = nodes[index].next;
    return head;
}
