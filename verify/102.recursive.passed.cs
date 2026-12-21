public IList<IList<int>> LevelOrder(TreeNode root)
{
    var levels = new List<IList<int>>();
    Visit(root, 0, levels);
    return levels;
}

void Visit(TreeNode node, int depth, List<IList<int>> levels)
{
    if (node == null) return;
    if (levels.Count == depth) levels.Add(new List<int>());
    levels[depth].Add(node.val);
    Visit(node.left, depth + 1, levels);
    Visit(node.right, depth + 1, levels);
}
