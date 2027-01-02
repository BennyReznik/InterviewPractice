function invertTree(root) {
    if (root === null) return null;
    return new TreeNode(root.val, invertTree(root.right), invertTree(root.left));
}
