class MinStack {
    constructor() {
        this.stack = [];
    }

    push(val) {
        this.stack.push(val);
    }

    pop() {
        this.stack.pop();
    }

    top() {
        return this.stack[this.stack.length - 1];
    }

    getMin() {
        let min = Infinity;
        for (const value of this.stack) min = Math.min(min, value);
        return min;
    }
}

// Done for you: the tests call this. values[i] is used when ops[i] is "push".
function run(ops, values) {
    const stack = new MinStack();
    const answers = [];
    for (let i = 0; i < ops.length; i++) {
        if (ops[i] === "push") stack.push(values[i]);
        else if (ops[i] === "pop") stack.pop();
        else if (ops[i] === "top") answers.push(stack.top());
        else answers.push(stack.getMin());
    }
    return answers;
}
