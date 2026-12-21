public IList<IList<int>> LevelOrder(TreeNode root)
{
    var levels = new List<IList<int>>();
    if (root == null) return levels;
    var queue = new Queue<TreeNode>();
    queue.Enqueue(root);
    while (queue.Count > 0)
    {
        var level = new List<int>();
        for (int i = 0; i < queue.Count; i++)
        {
            TreeNode node = queue.Dequeue();
            level.Add(node.val);
            if (node.left != null) queue.Enqueue(node.left);
            if (node.right != null) queue.Enqueue(node.right);
        }
        levels.Add(level);
    }
    return levels;
}
