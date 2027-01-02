function isValidBST(root) {
    if (root === null) return true;
    return allBetween(root.left, -Infinity, root.val) && allBetween(root.right, root.val, Infinity)
        && isValidBST(root.left) && isValidBST(root.right);
}

function allBetween(node, low, high) {
    if (node === null) return true;
    return node.val > low && node.val < high && allBetween(node.left, low, high) && allBetween(node.right, low, high);
}
