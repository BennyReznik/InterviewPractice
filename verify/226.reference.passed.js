function invertTree(root) {
    if (root === null) return null;
    const left = root.left;
    root.left = root.right;
    root.right = left;
    invertTree(root.left);
    invertTree(root.right);
    return root;
}
