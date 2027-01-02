function isValidBST(root) {
    let previous = -Infinity;
    function inOrder(node) {
        if (node === null) return true;
        if (!inOrder(node.left)) return false;
        if (node.val <= previous) return false;
        previous = node.val;
        return inOrder(node.right);
    }
    return inOrder(root);
}
