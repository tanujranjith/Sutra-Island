// In-page product examples only. No device access.
for (const group of document.querySelectorAll('[data-switch]')) {
  const buttons = group.querySelectorAll('button[aria-controls]');
  for (const button of buttons) {
    button.addEventListener('click', () => {
      for (const item of buttons) {
        item.setAttribute('aria-pressed', String(item === button));
        document.getElementById(item.getAttribute('aria-controls')).hidden = item !== button;
      }
    });
  }
}

const levels = document.querySelector('.levels');
for (let i = 0; i < 22; i++) {
  const dot = document.createElement('i');
  dot.style.setProperty('--i', i);
  dot.style.height = (5 + Math.abs(Math.sin(i * 1.4)) * 18) + 'px';
  levels.append(dot);
}

const field = document.getElementById('find');
const rows = Array.from(document.querySelectorAll('#command-list > div'));
const more = document.getElementById('expand-list');
let expanded = false;
function filterExamples() {
  const search = field.value.trim().toLowerCase();
  const matches = rows.filter(row => row.textContent.toLowerCase().includes(search));
  rows.forEach(row => {
    row.hidden = !matches.includes(row) || (!search && !expanded && rows.indexOf(row) >= 4);
  });
  document.querySelector('output').textContent = search ? matches.length + ' found' : '';
  document.getElementById('none').hidden = matches.length !== 0;
  more.hidden = Boolean(search);
  more.textContent = expanded ? 'Show fewer ↑' : 'See all ' + rows.length + ' examples ↓';
  more.setAttribute('aria-expanded', String(expanded));
}
field.addEventListener('input', filterExamples);
more.addEventListener('click', () => {
  expanded = !expanded;
  filterExamples();
  if (!expanded) more.scrollIntoView({ block: 'nearest' });
});
filterExamples();

const symbols = ['⌗','✧','◷','⌕','∑','⇩','↓','⌨','✎','↻'];
rows.forEach((row, index) => row.dataset.icon = symbols[index]);

// Two ribbons flex around stationary nodes. Each side has its own breathing rhythm.
function animateFlow(wave) {
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const canvas = document.createElement('canvas');
  const ctx = canvas.getContext('2d');
  if (!ctx) return;
  const toggle = document.createElement('button');
  toggle.type = 'button';
  toggle.className = 'waveControl';
  wave.parentElement.append(toggle);
  let playing = !reduced.matches;
  let visible = false, frame = 0, last = 0, phase = 0;
  let light = false, slowFrames = 0;
  function resize() {
    const scale = Math.min(devicePixelRatio, light ? 1 : 1.5,
      (light ? 1366 : 1920) / Math.max(1, wave.clientWidth));
    canvas.width = Math.round(wave.clientWidth * scale);
    canvas.height = Math.round(wave.clientHeight * scale);
    ctx.setTransform(canvas.width / 1440, 0, 0, canvas.height / 330, 0, 0);
    const color = ctx.createLinearGradient(0, 0, 1440, 0);
    color.addColorStop(0, '#50eae9');
    const narrow = wave.clientWidth <= 570;
    if (!narrow) color.addColorStop(.2, '#52bcf4');
    color.addColorStop(narrow ? .2 : .39, '#5289ff00');
    color.addColorStop(narrow ? .8 : .61, '#7986ff00');
    if (!narrow) color.addColorStop(.8, '#9983ff');
    color.addColorStop(1, '#bf81ff');
    ctx.strokeStyle = color;
    ctx.globalAlpha = .84;
    draw();
  }
  const samples = Array.from({length: 52}, (_, i) => {
    const x = i*13 - 48, u = x/520;
    return {x, u, arch: Math.sin(Math.PI*u), fold: Math.sin(2*Math.PI*u+.24),
      ripple: Math.cos(3*Math.PI*u), y:0, dx:0, dy:0, bow:0};
  });
  function draw() {
    ctx.clearRect(0, 0, 1440, 330);
    for (const right of [false, true]) {
      const t = right ? phase * .93 + 2.2 : phase;
      const bend = 68 * Math.cos(t) + 19 * Math.sin(1.73*t);
      const curl = 38 * Math.sin(1.31*t + .7);
      const twist = 1.35 * Math.sin(.83*t) + .45 * Math.cos(1.6*t);
      for (const p of samples) {
        const {u,arch,fold,ripple} = p;
        const angle = 4.4*u + twist + .6*arch*Math.sin(t);
        const width = 54 + 18*Math.cos(1.17*t)*arch;
        p.y = -bend*fold + curl*arch + 15*Math.cos(2.1*t)*ripple;
        p.dx = 40*Math.sin(angle);
        p.dy = width*Math.cos(angle);
        p.bow = 22*Math.sin(1.44*t + .5)*fold;
      }
      const strands = light ? 20 : 30;
      for (let i = 0; i < strands; i++) {
        const depth = 2*i/(strands-1) - 1;
        ctx.beginPath();
        let prevX, prevY;
        for (const p of samples) {
          const x = p.x + depth*p.dx;
          const distance = p.y + depth*p.dy + (1-depth*depth)*p.bow;
          // Soften the extremes so a deep fold never hits the canvas edge.
          const excess = Math.abs(distance)-120;
          const soft = excess <= 0 ? distance : Math.sign(distance)*(120+40*excess/(40+excess));
          const px = right ? 1440-x : x, py = 165 + soft;
          if (prevX === undefined) ctx.moveTo(px,py);
          else ctx.quadraticCurveTo(prevX,prevY,(prevX+px)/2,(prevY+py)/2);
          prevX = px;
          prevY = py;
        }
        ctx.stroke();
      }
    }
  }
  function tick(now) {
    if (last) {
      const elapsed = now - last;
      phase += Math.min(elapsed, 42) * .00105;
      // Ignore isolated stalls. Reduce pixel and stroke counts after sustained misses.
      if (!light) {
        slowFrames = elapsed > 24 ? slowFrames + 1 : Math.max(0, slowFrames - 1);
        if (slowFrames >= 12) {
          light = true;
          resize();
        }
      }
    }
    last = now;
    draw();
    frame = requestAnimationFrame(tick);
  }
  function sync() {
    cancelAnimationFrame(frame);
    last = 0;
    toggle.textContent = playing ? 'Ⅱ  Pause waves' : '▷  Play waves';
    wave.classList.toggle('moving', playing || phase > 0);
    if (visible && !document.hidden && playing) frame = requestAnimationFrame(tick);
  }
  wave.append(canvas);
  new ResizeObserver(resize).observe(wave);
  new IntersectionObserver(([entry]) => {
    visible = entry.isIntersecting;
    sync();
  }).observe(wave);
  toggle.onclick = () => { playing = !playing; sync(); };
  reduced.addEventListener('change', () => {
    playing = !reduced.matches;
    phase = 0;
    sync();
  });
  document.addEventListener('visibilitychange', sync);
}
animateFlow(document.querySelector('.voice .wave'));
