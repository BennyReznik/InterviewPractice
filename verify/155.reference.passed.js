class MinStack {
    constructor() {
        this.stack = [];
        this.mins = [];
    }

    push(val) {
        this.stack.push(val);
        this.mins.push(this.mins.length === 0 ? val : Math.min(val, this.getMin()));
    }

    pop() {
        this.stack.pop();
        this.mins.pop();
    }

    top() {
        return this.stack[this.stack.length - 1];
    }

    getMin() {
        return this.mins[this.mins.length - 1];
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
