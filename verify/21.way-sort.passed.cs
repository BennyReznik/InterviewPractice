public ListNode MergeTwoLists(ListNode list1, ListNode list2)
{
    var nodes = new List<ListNode>();
    for (var node = list1; node != null; node = node.next) nodes.Add(node);
    for (var node = list2; node != null; node = node.next) nodes.Add(node);
    nodes.Sort((a, b) => a.val.CompareTo(b.val));
    var dummy = new ListNode();
    var tail = dummy;
    foreach (var node in nodes)
    {
        tail.next = node;
        tail = node;
    }
    tail.next = null;
    return dummy.next;
}
