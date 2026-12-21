public TreeNode InvertTree(TreeNode root)
{
    if (root == null) return null;
    (root.left, root.right) = (root.right, root.left);
    return root;
}
