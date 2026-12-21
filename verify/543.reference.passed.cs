public int DiameterOfBinaryTree(TreeNode root)
{
    int best = 0;
    int Height(TreeNode node)
    {
        if (node == null) return 0;
        int left = Height(node.left);
        int right = Height(node.right);
        best = Math.Max(best, left + right);
        return 1 + Math.Max(left, right);
    }
    Height(root);
    return best;
}
