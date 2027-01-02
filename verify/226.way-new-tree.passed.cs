public TreeNode InvertTree(TreeNode root)
{
    if (root == null) return null;
    return new TreeNode(root.val, InvertTree(root.right), InvertTree(root.left));
}
