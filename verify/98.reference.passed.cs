public bool IsValidBST(TreeNode root)
{
    return InRange(root, null, null);
}

bool InRange(TreeNode node, int? low, int? high)
{
    if (node == null) return true;
    if (node.val <= low || node.val >= high) return false;
    return InRange(node.left, low, node.val) && InRange(node.right, node.val, high);
}
