long previous = long.MinValue;

public bool IsValidBST(TreeNode root)
{
    if (root == null) return true;
    if (!IsValidBST(root.left)) return false;
    if (root.val <= previous) return false;
    previous = root.val;
    return IsValidBST(root.right);
}
