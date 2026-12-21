public int KthSmallest(TreeNode root, int k)
{
    var queue = new Queue<TreeNode>();
    queue.Enqueue(root);
    while (true)
    {
        var node = queue.Dequeue();
        if (--k == 0) return node.val;
        if (node.left != null) queue.Enqueue(node.left);
        if (node.right != null) queue.Enqueue(node.right);
    }
}
