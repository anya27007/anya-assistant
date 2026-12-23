// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';

    const barCount = 64;
    const ctx = document.querySelector('#sphere canvas').getContext('2d');
    ctx.translate(320, 320);
    ctx.scale(2, 2);
    const gradient = ctx.createLinearGradient(0, 101, 0, 142);
    gradient.addColorStop(0, '#eba3f5');
    gradient.addColorStop(1, '#ff589f');
    ctx.fillStyle = gradient;
    let amplitude = 0, target = 0, frame;

    function draw() {
        amplitude += (target - amplitude) * (target > amplitude ? .5 : .16);
        if (Math.abs(target - amplitude) < .005) amplitude = target;
        ctx.clearRect(-160, -160, 320, 320);
        ctx.save();
        const inner = 101 - 12 * amplitude;
        const length = 16 + 54 * amplitude;
        for (let i = 0; i < barCount; i++) {
            ctx.beginPath();
            ctx.roundRect(-3, inner, 6, length, 3);
            ctx.fill();
            ctx.rotate(2 * Math.PI / barCount);
        }
        ctx.restore();
        frame = amplitude === target ? null : requestAnimationFrame(draw);
    }

    window.Anya.pulse = rms => {
        target = Math.min(1, Math.max(0, (20 * Math.log10(rms) + 62) / 42));
        if (!frame) draw();
    };
    window.Anya.pulse(0);
})();
