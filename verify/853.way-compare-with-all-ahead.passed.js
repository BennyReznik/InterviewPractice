function carFleet(target, position, speed) {
    let fleets = 0;
    for (let i = 0; i < position.length; i++) {
        const time = (target - position[i]) / speed[i];
        let leads = true;
        for (let j = 0; j < position.length; j++) {
            const other = (target - position[j]) / speed[j];
            if (position[j] > position[i] && other >= time) leads = false;
        }
        if (leads) fleets++;
    }
    return fleets;
}
