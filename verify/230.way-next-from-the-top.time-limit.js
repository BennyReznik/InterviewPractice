function kthSmallest(root, k) {
    let last = -Infinity;
    for (let i = 0; i < k; i++) last = smallestAbove(root, last);
    return last;
}

function smallestAbove(node, last) {
    if (node === null) return Infinity;
    const best = Math.min(smallestAbove(node.left, last), smallestAbove(node.right, last));
    return node.val > last ? Math.min(best, node.val) : best;
}
