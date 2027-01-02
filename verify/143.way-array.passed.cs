public void ReorderList(ListNode head)
{
    var nodes = new List<ListNode>();
    for (var node = head; node != null; node = node.next) nodes.Add(node);
    int left = 0, right = nodes.Count - 1;
    while (left < right)
    {
        nodes[left].next = nodes[right];
        left++;
        if (left < right) nodes[right].next = nodes[left];
        right--;
    }
    nodes[nodes.Count / 2].next = null;
}
