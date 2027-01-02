public int DiameterOfBinaryTree(TreeNode root)
{
    if (root == null) return 0;
    int here = Height(root.left) + Height(root.right);
    int below = Math.Max(DiameterOfBinaryTree(root.left), DiameterOfBinaryTree(root.right));
    return Math.Max(here, below);
}

int Height(TreeNode node) => node == null ? 0 : 1 + Math.Max(Height(node.left), Height(node.right));
