public ListNode MiddleNode(ListNode head)
{
    int count = 0;
    for (var node = head; node != null; node = node.next) count++;
    var middle = head;
    for (int i = 0; i < count / 2; i++) middle = middle.next;
    return middle;
}
