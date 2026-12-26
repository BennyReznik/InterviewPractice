function isValidBST(root) {
    function inRange(node, low, high) {
        if (node === null) return true;
        if (node.val <= low || node.val >= high) return false;
        return inRange(node.left, low, node.val) && inRange(node.right, node.val, high);
    }
    return inRange(root, -Infinity, Infinity);
}
