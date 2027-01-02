public bool IsValidBST(TreeNode root)
{
    if (root == null) return true;
    return AllBetween(root.left, long.MinValue, root.val) && AllBetween(root.right, root.val, long.MaxValue)
        && IsValidBST(root.left) && IsValidBST(root.right);
}

bool AllBetween(TreeNode node, long low, long high) =>
    node == null || node.val > low && node.val < high && AllBetween(node.left, low, high) && AllBetween(node.right, low, high);
