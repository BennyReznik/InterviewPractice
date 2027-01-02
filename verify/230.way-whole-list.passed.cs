public int KthSmallest(TreeNode root, int k)
{
    var values = new List<int>();
    InOrder(root, values);
    return values[k - 1];
}

void InOrder(TreeNode node, List<int> values)
{
    if (node == null) return;
    InOrder(node.left, values);
    values.Add(node.val);
    InOrder(node.right, values);
}
