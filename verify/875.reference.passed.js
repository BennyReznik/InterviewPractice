function minEatingSpeed(piles, h) {
    let low = 1, high = 1;
    for (const pile of piles) high = Math.max(high, pile);
    while (low < high) {
        const speed = Math.floor((low + high) / 2);
        let hours = 0;
        for (const pile of piles) hours += Math.ceil(pile / speed);
        if (hours <= h) high = speed;
        else low = speed + 1;
    }
    return low;
}
