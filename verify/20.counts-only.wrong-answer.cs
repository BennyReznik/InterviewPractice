public bool IsValid(string s)
{
    int round = 0, square = 0, curly = 0;
    foreach (char c in s)
    {
        if (c == '(') round++; else if (c == ')') round--;
        else if (c == '[') square++; else if (c == ']') square--;
        else if (c == '{') curly++; else curly--;
        if (round < 0 || square < 0 || curly < 0) return false;
    }
    return round == 0 && square == 0 && curly == 0;
}
