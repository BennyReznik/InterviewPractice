function dailyTemperatures(temperatures) {
    const answer = new Array(temperatures.length).fill(0);
    for (let i = 0; i < temperatures.length; i++) {
        let j = i + 1;
        while (j < temperatures.length && temperatures[j] <= temperatures[i]) j++;
        if (j < temperatures.length) answer[i] = j - i;
    }
    return answer;
}
