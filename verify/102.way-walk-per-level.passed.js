function levelOrder(root) {
    const levels = [];
    while (true) {
        const level = [];
        collect(root, levels.length, level);
        if (level.length === 0) return levels;
        levels.push(level);
    }
}

function collect(node, depth, level) {
    if (node === null) return;
    if (depth === 0) level.push(node.val);
    else {
        collect(node.left, depth - 1, level);
        collect(node.right, depth - 1, level);
    }
}
