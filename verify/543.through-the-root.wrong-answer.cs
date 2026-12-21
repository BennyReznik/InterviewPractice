public int DiameterOfBinaryTree(TreeNode root)
{
    return Height(root.left) + Height(root.right);
}

int Height(TreeNode node) => node == null ? 0 : 1 + Math.Max(Height(node.left), Height(node.right));
