public TreeNode InvertTree(TreeNode root)
{
    if (root == null) return null;
    root.left = InvertTree(root.right);
    root.right = InvertTree(root.left);
    return root;
}
