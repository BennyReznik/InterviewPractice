function levelOrder(root) {
    const levels = [];
    function visit(node, depth) {
        if (node === null) return;
        if (levels.length === depth) levels.push([]);
        levels[depth].push(node.val);
        visit(node.left, depth + 1);
        visit(node.right, depth + 1);
    }
    visit(root, 0);
    return levels;
}
