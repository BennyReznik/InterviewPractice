public int KthSmallest(TreeNode root, int k)
{
    long last = long.MinValue;
    for (int i = 0; i < k; i++) last = SmallestAbove(root, last);
    return (int)last;
}

// Looks at every node for the smallest value above the last one.
long SmallestAbove(TreeNode node, long last)
{
    if (node == null) return long.MaxValue;
    long best = Math.Min(SmallestAbove(node.left, last), SmallestAbove(node.right, last));
    return node.val > last ? Math.Min(best, node.val) : best;
}
