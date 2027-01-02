public bool HasCycle(ListNode head)
{
    int steps = 0;
    for (var node = head; node != null; node = node.next)
    {
        var earlier = head;
        for (int i = 0; i < steps; i++)
        {
            if (earlier == node) return true;
            earlier = earlier.next;
        }
        steps++;
    }
    return false;
}
