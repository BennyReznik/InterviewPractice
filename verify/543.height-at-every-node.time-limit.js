function diameterOfBinaryTree(root) {
    const height = node => node === null ? 0 : 1 + Math.max(height(node.left), height(node.right));
    if (root === null) return 0;
    return Math.max(height(root.left) + height(root.right), diameterOfBinaryTree(root.left), diameterOfBinaryTree(root.right));
}
