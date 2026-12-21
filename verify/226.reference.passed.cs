public TreeNode InvertTree(TreeNode root)
{
    if (root == null) return null;
    TreeNode left = root.left;
    root.left = root.right;
    root.right = left;
    InvertTree(root.left);
    InvertTree(root.right);
    return root;
}
