function kthSmallest(root, k) {
    const values = [];
    function inOrder(node) {
        if (node === null) return;
        inOrder(node.left);
        values.push(node.val);
        inOrder(node.right);
    }
    inOrder(root);
    return values[k - 1];
}
