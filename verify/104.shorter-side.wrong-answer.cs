public int MaxDepth(TreeNode root)
{
    if (root == null) return 0;
    return 1 + Math.Min(MaxDepth(root.left), MaxDepth(root.right));
}
