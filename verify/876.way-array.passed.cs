public ListNode MiddleNode(ListNode head)
{
    var nodes = new List<ListNode>();
    for (var node = head; node != null; node = node.next) nodes.Add(node);
    return nodes[nodes.Count / 2];
}
