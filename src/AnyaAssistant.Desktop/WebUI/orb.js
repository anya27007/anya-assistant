// Длины лучей в исходном кадре Figma, по часовой стрелке от нижней точки.
{
    const bars = [16,48.39,48.8,25.39,19.3,23.69,33.19,16.59,48.89,58.69,33,31.3,37.19,21.39,16.3,34.09,49,32.5,36.8,56.39,40.89,17.09,21.5,24.19,24.69,32.69,57.19,48.5,18.8,43.09,36,18.3,20.5,38.89,41.19,19.5,52.59,54.8,27.39,26.59,22,22.69,18.39,45.3,55.69,30.69,37.59,48.19,30.3,16.69,24.19,38.39,27.19,38.89,59.69,44.09,20.3,33.09,20.89,19,29.5,51.19,44.69,22.59];
    const ctx = document.querySelector('#sphere canvas').getContext('2d');
    ctx.translate(320,320);
    ctx.scale(2,2);
    const gradient = ctx.createLinearGradient(0,101,0,142);
    gradient.addColorStop(0,'#eba3f5');
    gradient.addColorStop(1,'#ff589f');
    ctx.fillStyle = gradient;
    window.pulse = level => {
        ctx.clearRect(-160,-160,320,320);
        ctx.save();
        for (const height of bars) {
            ctx.beginPath();
            ctx.roundRect(-3,101,6,Math.min(59,height * (1 + Math.min(level,1)*.65)),3);
            ctx.fill();
            ctx.rotate(2*Math.PI/bars.length);
        }
        ctx.restore();
    };
    window.pulse(0);
}
