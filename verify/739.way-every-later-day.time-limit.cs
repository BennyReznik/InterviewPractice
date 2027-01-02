public int[] DailyTemperatures(int[] temperatures)
{
    var answer = new int[temperatures.Length];
    for (int i = 0; i < temperatures.Length; i++)
    {
        int j = i + 1;
        while (j < temperatures.Length && temperatures[j] <= temperatures[i]) j++;
        if (j < temperatures.Length) answer[i] = j - i;
    }
    return answer;
}
