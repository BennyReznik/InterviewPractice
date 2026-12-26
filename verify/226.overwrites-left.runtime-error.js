function invertTree(root) {
    if (root === null) return null;
    root.left = root.right;
    root.right = root.left;
    invertTree(root.left);
    return root;
}
