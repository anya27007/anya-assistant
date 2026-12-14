// Нити рисуются в координатах сферы. Громкость меняет радиус и волны.
const canvas = document.querySelector('#orb'), pen = canvas.getContext('2d');
const motion = matchMedia('(prefers-reduced-motion: reduce)');
let level = 0, target = 0, last = 0;
window.pulse = value => { target = Math.min(1, Math.max(0, value)); };
const tau = Math.PI * 2;
let seed = 539;
function random() { seed = (Math.imul(seed,1664525)+1013904223)>>>0; return seed/4294967296; }
const dust = Array.from({length:1000}, () => [random()*tau, .89+random()**2*.47, random(),random()]);
function paint(now) {
    requestAnimationFrame(paint);
    if(document.hidden || now-last < (motion.matches ? 100 : 32)) return;
    last = now;
    const px = Math.min(1120,Math.ceil(canvas.clientWidth * (devicePixelRatio || 1)));
    if (canvas.width !== px) canvas.width = canvas.height = px;
    if (!px) return;
    level += (target-level)*(level<target?.53:.22);
    target *= .84;
    const mode = document.body.dataset.mode;
    const t = motion.matches ? 0 : now*.00042;
    const voice = motion.matches ? level*.2 : level;
    const spin = mode==='thinking' ? .19*Math.sin(t*4) : 0;
    pen.setTransform(px/640,0,0,px/640,px/2,px/2);
    pen.clearRect(-320,-320,640,640);
    pen.save();
    const scale = 1 + .022*Math.sin(t*2.6) + voice*.135;
    pen.scale(scale,scale);
    pen.rotate(-.36+.11*Math.sin(t)+spin);
    const base = pen.createRadialGradient(4,-10,5,0,0,211);
    [[0,'#100911'],[.59,'#200d1d'],[.83,'#551832'],[.96,'#da4777'],[1,'#ff91b8']].forEach(([r,c])=>base.addColorStop(r,c));
    pen.fillStyle=base;
    pen.beginPath();pen.arc(0,0,207,0,tau);pen.fill();
    pen.globalCompositeOperation='lighter';
    for (const [a,r,k,v] of dust) {
        const theta=a+t*(k-.5)*.18, radius=r*212+5*Math.sin(t*3+v*8);
        pen.fillStyle='rgba(255,123,171,'+(k*(.36+.26*Math.sin(t*3+v*30)))+')';
        pen.fillRect(radius*Math.cos(theta),radius*Math.sin(theta),v*1.85+.35,v*1.85+.35);
    }
    // Волны на широтах с уплотнением линий в местах сгиба.
    for(let i=0;i<=188;i++){
        const a = Math.PI*(i/188-.5), y = Math.sin(a), r = Math.cos(a);
        const bright=.5+.5*Math.cos(a*9+t*1.6);
        pen.beginPath();
        for(let j=0;j<=120;j++){
            const b = Math.PI*j/120, x = r*Math.cos(b), z = r*Math.sin(b);
            const u = y*5.2+x*3.4+t*1.6;
            const wave = (.19*Math.sin(u)+.115*Math.cos(x*5.8-y*3+t)+
                .045*Math.cos(y*11+t*2+x*5)+voice*.09*Math.sin(11*x+8*y-t*9));
            const dx = .12*Math.cos(y*5.4+x*3+t*1.4)*z;
            const dy = wave*z;
            const radius = 208 + 3*Math.sin(5*x+3*y+t*2)+voice*9*Math.sin(x*6-y*8+t*7);
            pen.lineTo((x+dx)*radius,(y+dy)*radius);
        }
        pen.lineWidth = i%4===0?1.35:.78;
        pen.strokeStyle='rgba(255,'+(56+bright*67)+','+(105+bright*54)+','+(.16+bright*.26+voice*.12)+')';
        pen.stroke();
    }
    for(let i=0;i<30;i++){
        pen.beginPath();
        for(let j=0;j<=190;j++){
            const a=tau*j/190;
            const r=204+Math.sin(3*a+t+i*.18)*7+Math.sin(5*a-t*1.7)*4+i*.31+voice*11*Math.cos(a*6+t*6);
            pen.lineTo(r*Math.cos(a),r*Math.sin(a));
        }
        pen.strokeStyle='rgba(255,109,159,.14)';pen.lineWidth=.86;pen.stroke();
    }
    pen.restore();
}
requestAnimationFrame(paint);
