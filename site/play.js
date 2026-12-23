(() => {
  const $ = s => document.querySelector(s);
  const all = s => [...document.querySelectorAll(s)];
  const reduce = matchMedia('(prefers-reduced-motion: reduce)');
  const stamp = n => Math.floor(n / 60) + ':' + String(n % 60).padStart(2, '0');

  function picker(box) {
    const icons = ['😀 grin happy smile','😂 laugh joy tears','😍 love heart eyes','🥳 party birthday','😊 blush smile','😎 cool sunglasses','👍 thumbs up yes','👏 clap hands','❤️ red heart love','🔥 fire hot','✨ sparkles stars','🎉 party celebrate','💜 purple heart','🙌 yay hands','🙂 smile','🤝 handshake','🚀 rocket','☕ coffee','🌊 wave sea','✅ check done','💡 idea','👋 wave hello','😢 cry sad','🤔 think'];
    box.innerHTML = '<input type="search" aria-label="Search example emoji" placeholder="Search emoji"><div class="symbols"></div><div class="message"><span aria-live="polite">Looks good!</span><button aria-label="Clear reactions">↺</button></div>';
    const input = box.querySelector('input'), list = box.querySelector('.symbols'), msg = box.querySelector('span');
    box.querySelector('button').onclick = () => msg.textContent = 'Looks good!';
    function fill() {
      list.replaceChildren();
      for (const item of icons.filter(x => x.includes(input.value.trim().toLowerCase()))) {
        const b = document.createElement('button');
        b.textContent = item.split(' ')[0];
        b.setAttribute('aria-label',item.slice(b.textContent.length+1));
        b.onclick = () => {
          if (msg.textContent.length > 22) msg.textContent = 'Looks good!';
          msg.textContent += ' ' + b.textContent;
        };
        list.append(b);
      }
      if (!list.children.length) list.textContent = 'Try “heart” or “party”';
    }
    input.oninput = fill;
    input.onkeydown = e => { if (e.key === 'Enter') list.firstElementChild?.click(); };
    fill();
  }
  all('.picker').forEach(picker);
  const edit = $('#tryEdit');
  if (edit) {
    edit.onclick = () => {
      const after = edit.getAttribute('aria-pressed') !== 'true';
      edit.setAttribute('aria-pressed', after);
      $('#sentence').textContent = after ? 'Could you send me the slides by Friday? Thanks!' : 'Send me the slides by Friday.';
      edit.textContent = after ? 'Show original' : 'Make it friendlier';
    };
  }
  if (!$('#features')) return;

  function clock(box, duration) {
    box.innerHTML = '<div><small>Focus</small><strong></strong></div><button>Start</button><button aria-label="Reset timer">↺</button>';
    const [toggle, reset] = box.querySelectorAll('button');
    let left = duration * 1000, end, interval;
    function render() {
      box.querySelector('strong').textContent = left ? stamp(Math.ceil(left / 1000)) : 'Done';
      toggle.textContent = interval ? 'Pause' : left === 0 ? 'Again' : left < duration*1000 ? 'Resume' : 'Start';
    }
    function stop() { clearInterval(interval); interval = null; }
    function tick() {
      left = Math.max(0,end-Date.now());
      if (!left || !box.isConnected) stop();
      render();
    }
    toggle.onclick = () => {
      if (interval) { tick(); stop(); }
      else { end = Date.now() + (left || duration * 1000); interval = setInterval(tick,200); tick(); }
      render();
    };
    reset.onclick = () => { stop(); left = duration * 1000; render(); };
    render();
  }
  const phrases = all('.voiceStage p').map(p => {
    const node = p.firstChild;
    p.setAttribute('aria-label',node.data);
    return {node,text:node.data};
  });
  let writing;
  function type() {
    clearInterval(writing);
    const {node,text} = phrases.find(x => !x.node.parentElement.parentElement.hidden);
    node.data = text;
    if (reduce.matches) return;
    const words = text.split(' ');
    let i = 1;
    node.data = words[0];
    writing = setInterval(() => {
      node.data = words.slice(0,++i).join(' ');
      if (i >= words.length) clearInterval(writing);
    },210);
  }
  const observer = new IntersectionObserver(([entry]) => {
    if (entry.isIntersecting) { type(); observer.disconnect(); }
  },{threshold:.5});
  observer.observe($('.voiceStage'));
  $('.voice .choices').addEventListener('click',type);
  reduce.addEventListener('change',type);

  // Parse a bounded arithmetic expression without executing visitor input.
  function calculate(query) {
    const units = {km:[1000,'length'],m:[1,'length'],mi:[1609.344,'length'],ft:[.3048,'length'],cm:[.01,'length'],in:[.0254,'length'],kg:[1,'mass'],lb:[.45359237,'mass'],g:[.001,'mass'],min:[60,'time'],h:[3600,'time'],s:[1,'time']};
    const q = query.toLowerCase().replace(/\s/g,'').replaceAll('×','*').replaceAll('÷','/');
    const fmt = n => Number.isFinite(n) ? String(+n.toFixed(6)) : null;
    let m = q.match(/^(-?\d+(?:\.\d+)?)([a-z]+)to([a-z]+)$/);
    if (m) {
      const [,n,a,b] = m;
      if (a==='c' && b==='f') return fmt(n*1.8+32)+' °F';
      if (a==='f' && b==='c') return fmt((n-32)/1.8)+' °C';
      if (Object.hasOwn(units,a) && Object.hasOwn(units,b) && units[a][1]===units[b][1]) return fmt(n*units[a][0]/units[b][0])+' '+b;
      return;
    }
    m = q.match(/^(-?\d*)x([+-]\d+)?=(-?\d+)$/);
    if (m) {
      const a = m[1]==='-' ? -1 : Number(m[1]||1);
      return a ? 'x = '+fmt((m[3]-(m[2]||0))/a) : null;
    }
    if (!/^[\d.+*/()-]{1,80}$/.test(q) || !/[+*/-]/.test(q)) return;
    let i=0;
    function atom() {
      if (q[i]==='-') { i++; return -atom(); }
      if (q[i]==='(') { i++; const v=sum(); return q[i++]===')' ? v : NaN; }
      const n=q.slice(i).match(/^(?:\d+\.?\d*|\.\d+)/);
      if (!n) return NaN;
      i+=n[0].length; return Number(n[0]);
    }
    function product() {
      let v=atom();
      while (q[i]==='*'||q[i]==='/') v=q[i++]==='*' ? v*atom() : v/atom();
      return v;
    }
    function sum() {
      let v=product();
      while (q[i]==='+'||q[i]==='-') v=q[i++]==='+' ? v+product() : v-product();
      return v;
    }
    const result=sum();
    return i===q.length ? fmt(result) : null;
  }
  const input = $('#find'), result = $('#previewResult'), examples = all('#command-list>div');
  let selected = -1;
  const visible = () => examples.filter(r => !r.hidden);
  function highlight(i) {
    selected = i;
    examples.forEach(r => r.classList.toggle('picked',r===visible()[selected]));
    if (selected>=0) {
      visible()[selected].scrollIntoView({block:'nearest'});
      $('#keyStatus').textContent=visible()[selected].querySelector('h3').textContent;
    }
  }
  function show(text) {
    result.hidden = false;
    result.textContent = text;
    $('#keyStatus').textContent = text;
    $('#none').hidden = true;
  }
  function search() {
    highlight(-1);
    result.hidden = true; result.replaceChildren();
    const value = calculate(input.value);
    $('#keyStatus').textContent = '';
    const timer = input.value.trim().match(/^timer (\d{1,3})\s*(s|sec(?:onds?)?|m|min(?:utes?)?)$/i);
    if (value || timer && +timer[1]) {
      examples.forEach(r => r.hidden=true);
      $('.finder output').textContent='';
      if (value) show(value.startsWith('x =') ? value : '= '+value);
      else {
        show('');
        result.innerHTML='<div class="clockDemo"></div>';
        clock(result.firstChild, timer[1]*(timer[2].toLowerCase().startsWith('s')?1:60));
      }
    }
  }
  input.addEventListener('input',search);
  function run(row) {
    const index = examples.indexOf(row);
    if (index===2 || index===4) {
      input.value=row.querySelector('code').textContent;
      input.dispatchEvent(new Event('input'));
      result.querySelector('button')?.click();
      return;
    }
    show(['Screenshot preview · Region selected. Draw, blur or save a PNG.','Ask Screen · Your next meeting starts at 12:45.','','Google preview · train times','','Drop tray · Slides.pdf ready to drag','Slides.pdf · 8.2 MB of 10 MB','Keyboard shortcuts · Ctrl + Alt + J opens Emoji','', 'Updates · You’re up to date.'][index]);
    if (index===8) {
      result.innerHTML='<input aria-label="Practice note" placeholder="Write a temporary note…" maxlength="160">';
      result.firstChild.focus();
    }
  }
  examples.forEach(r => {
    r.tabIndex=0; r.setAttribute('role','button');
    r.onclick=()=>run(r);
    r.onkeydown=e=>{if (['Enter',' '].includes(e.key)) {e.preventDefault();run(r);}};
  });
  input.onkeydown=e=>{
    const options=visible();
    if (e.key==='Escape') { input.value=''; input.dispatchEvent(new Event('input')); return; }
    if (e.key==='Enter') {
      e.preventDefault();
      if (options.length) run(options[Math.max(0,selected)]);
      else result.querySelector('button')?.click();
    }
    if (options.length && ['ArrowDown','ArrowUp'].includes(e.key)) {
      e.preventDefault();
      highlight(e.key==='ArrowDown' ? (selected+1)%options.length : selected<=0 ? options.length-1 : selected-1);
    }
  };
  $('#expand-list').addEventListener('click',()=>highlight(-1));
  all('.query').forEach(b=>b.onclick=()=>{
    input.value=b.textContent; input.dispatchEvent(new Event('input')); input.focus();
  });
})();
