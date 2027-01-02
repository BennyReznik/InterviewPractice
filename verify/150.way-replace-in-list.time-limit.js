function evalRPN(tokens) {
    let list = [...tokens];
    while (list.length > 1) {
        const i = list.findIndex(t => ['+', '-', '*', '/'].includes(t));
        const a = Number(list[i - 2]), b = Number(list[i - 1]);
        let result;
        if (list[i] === '+') result = a + b;
        else if (list[i] === '-') result = a - b;
        else if (list[i] === '*') result = a * b;
        else result = Math.trunc(a / b);
        list = [...list.slice(0, i - 2), String(result), ...list.slice(i + 1)];
    }
    return Number(list[0]);
}
