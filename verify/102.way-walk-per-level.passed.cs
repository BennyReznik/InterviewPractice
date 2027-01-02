public IList<IList<int>> LevelOrder(TreeNode root)
{
    var levels = new List<IList<int>>();
    while (true)
    {
        var level = new List<int>();
        Collect(root, levels.Count, level);
        if (level.Count == 0) return levels;
        levels.Add(level);
    }
}

void Collect(TreeNode node, int depth, List<int> level)
{
    if (node == null) return;
    if (depth == 0) level.Add(node.val);
    else
    {
        Collect(node.left, depth - 1, level);
        Collect(node.right, depth - 1, level);
    }
}
