function diameterOfBinaryTree(root) {
    if (root === null) return 0;
    const here = height(root.left) + height(root.right);
    const below = Math.max(diameterOfBinaryTree(root.left), diameterOfBinaryTree(root.right));
    return Math.max(here, below);
}

function height(node) {
    return node === null ? 0 : 1 + Math.max(height(node.left), height(node.right));
}
