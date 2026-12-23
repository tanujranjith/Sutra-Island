(() => {
  const $ = (s, root=document) => root.querySelector(s);
  const all = (s, root=document) => [...root.querySelectorAll(s)];
  const tabs = $('.landscape .choices');
  const show = name => $('[aria-controls='+name+']',tabs).click();
  const pad = n => String(n).padStart(2,'0');
  const time = n => (n>=3600 ? Math.floor(n/3600)+':' : '')+pad(Math.floor(n/60)%60)+':'+pad(n%60);
  const paths = {
    timer:'M9 2h6M12 2v3M18 7l2-2M12 9v5M20 13a8 8 0 1 1-16 0 8 8 0 1 1 16 0',
    emoji:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M8 14q4 6 8 0M9 9v1M15 9v1',
    close:'M5 5l14 14M19 5L5 19', up:'M5 15l7-7 7 7', play:'M6 4l13 8-13 8Z',
    pause:'M8 5v14M16 5v14', next:'M5 5l11 7-11 7ZM19 5v14',
    previous:'M19 5L8 12l11 7ZM5 5v14', reset:'M4 10a8 8 0 1 1 1 7M4 4v6h6',
    pin:'M15 3l6 6-4 1-4 5v5l-9-9h5l5-4Z M8 16l-5 5',
    search:'M16 10a6 6 0 1 1-12 0 6 6 0 1 1 12 0M15 15l6 6',
    recent:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M12 6v6l4 2',
    sound:'M3 9h4l5-5v16l-5-5H3ZM16 8q4 4 0 8M19 5q7 7 0 14',
    mute:'M3 9h4l5-5v16l-5-5H3ZM16 9l6 6M22 9l-6 6'
  };
  const icon = name => '<svg aria-hidden="true" viewBox="0 0 24 24"><path d="'+paths[name]+'"/></svg>';
  const btn = (name,label) => '<button class="act-'+name+'" title="'+label+'" aria-label="'+label+'">'+icon(name)+'</button>';
  const brand = '<i class="brandMark"></i>';
  const deck = $('.deck');
  deck.innerHTML = `<div class="actTop">${brand} Sutra Island <small>Media &amp; system</small><div></div>
    ${btn('emoji','Emoji')}${btn('timer','Timers')}${btn('up','Collapse island')}</div>
    <div class="deckBody"><div class="playerArt"></div><div class="player">
    <small class="playState">♫　PAUSED</small><strong></strong><div class="artist"></div>
    <input class="scrub" type="range" min="0" aria-label="Track position">
    <div class="stamps"><span></span><span></span></div>
    <div class="transport">${btn('previous','Previous track')}<button aria-label="Back 30 seconds"><svg aria-hidden="true" viewBox="0 0 24 24"><path d="M4 7a10 10 0 1 1-1 9M4 2v5h5"/></svg><small>30</small></button>
    ${btn('play','Play')}<button aria-label="Forward 30 seconds"><svg aria-hidden="true" viewBox="0 0 24 24"><path d="M20 7a10 10 0 1 0 1 9M20 2v5h-5"/></svg><small>30</small></button>${btn('next','Next track')}</div></div>
    <aside><strong></strong><div class="today"></div><div class="stats"><div>Memory<b>42%</b><i></i></div><div>Network<b>1.2 Mbps</b><i></i></div></div><small>✓　Sample system activity</small></aside></div>
    <div class="volume">${btn('sound','Mute')}<div>Volume<small></small></div><button aria-label="Volume down">−</button><input type="range" aria-label="Sample volume" value="64"><button aria-label="Volume up">+</button></div>
    <button class="folded" aria-label="Expand island"><i></i><span></span><b></b></button>`;
  const media = [
    ['Low Tide','Azure Coast','Apple Music','si-hero-bg.jpg',186],
    ['First Light','Juniper Vale','YouTube','mountains-preview.jpg',224],
    ['Blue Hour','Night Ferry','Spotify','news/tidal-fold-background.webp',198]
  ];
  let track=0, position=48, playing=false, since=0, lastVolume=64;
  const scrub=$('.scrub'), play=$('.act-play'), volume=$('.volume input');
  function progress() {
    const elapsed=playing ? Math.floor((performance.now()-since)/1000) : position;
    if(elapsed>=+scrub.max && playing) return change(1);
    scrub.value=elapsed;
    scrub.style.setProperty('--level',100*elapsed/scrub.max+'%');
    $('.stamps span').textContent=time(elapsed);
    $('.stamps span:last-child').textContent='−'+time(scrub.max-elapsed);
    scrub.setAttribute('aria-valuetext',time(elapsed));
  }
  function seek(n) {
    position=Math.min(+scrub.max,Math.max(0,n));
    since=performance.now()-position*1000;
    progress();
  }
  function change(step) {
    track=(track+step+media.length)%media.length;
    const [name,artist,source,art,duration]=media[track];
    $('.player strong').textContent=name;
    $('.artist').textContent=artist+'　|　'+source;
    deck.style.setProperty('--art','url('+art+')');
    $('.folded span').innerHTML=name+'<small>'+source+'</small>';
    scrub.max=duration;
    seek(step?0:position);
  }
  function updateClock(){
    const date=new Date(), hours=date.toLocaleTimeString('en-US',{hour:'numeric',minute:'2-digit'});
    $('.deck aside strong').textContent=hours;
    $('.today').textContent=date.toLocaleDateString('en-US',{weekday:'short',month:'short',day:'numeric'});
    $('.folded b').innerHTML=hours.split(' ')[0]+'<small>▰ 96%</small>';
  }
  change(0); updateClock(); setInterval(updateClock,30000);
  play.onclick=()=>{
    playing=!playing;
    seek(+scrub.value);
    play.innerHTML=icon(playing?'pause':'play');
    play.title=playing?'Pause':'Play';
    play.setAttribute('aria-label',play.title);
    $('.playState').textContent=playing?'♫　NOW PLAYING':'♫　PAUSED';
  };
  scrub.oninput=()=>seek(+scrub.value);
  $('.act-previous').onclick=()=>change(-1);
  $('.act-next').onclick=()=>change(1);
  const transport=all('.transport button');
  transport[1].onclick=()=>seek(+scrub.value-30);
  transport[3].onclick=()=>seek(+scrub.value+30);
  $('.act-up').onclick=()=>{deck.classList.add('compact');$('.folded').focus({preventScroll:true});};
  $('.folded').onclick=()=>{deck.classList.remove('compact');$('.act-up').focus({preventScroll:true});};
  $('.act-timer').onclick=()=>show('time');
  $('.act-emoji').onclick=()=>show('emotes');
  function adjust(n){
    volume.value=n;
    volume.style.setProperty('--level',volume.value+'%');
    $('.volume small').textContent=volume.value+'% · Speakers';
    if(+volume.value) lastVolume=+volume.value;
    const mute=$('.act-sound');
    mute.innerHTML=icon(+volume.value?'sound':'mute');
    mute.title=+volume.value?'Mute':'Unmute';
    mute.setAttribute('aria-label',mute.title);
  }
  volume.oninput=()=>adjust(volume.value);
  $('.act-sound').onclick=()=>adjust(+volume.value?0:lastVolume);
  $('.volume button:nth-of-type(2)').onclick=()=>adjust(+volume.value-2);
  $('.volume button:last-child').onclick=()=>adjust(+volume.value+2);
  $('.volume').addEventListener('wheel',e=>{
    if(e.ctrlKey) return;
    e.preventDefault(); adjust(+volume.value-Math.sign(e.deltaY)*2);
  },{passive:false});
  adjust(64);

  const timers=$('.timers');
  timers.innerHTML=`<div class="actTop">${brand}<b>Timer</b><div class="modes"><button aria-pressed="true">${icon('timer')}Timer</button><button aria-pressed="false">Alarm</button><button aria-pressed="false">Stopwatch</button></div>${btn('close','Close timers')}</div>
    <div class="modeBody"><div class="timerMain"><div class="dialSide"><div class="dial"><small></small><strong></strong><span></span></div>
    <div class="dialBtns">${btn('reset','Reset timer')}<button class="primary"></button><button>+1m</button></div></div>
    <div class="timerSide"><strong>Your timers</strong><div class="timerList"></div><div class="presets"></div></div></div>
    <form class="timerForm"><label>Hours<input type="number" min="0" max="99" value="00"></label>:<label>Minutes<input type="number" min="0" max="59" value="10"></label>:<label>Seconds<input type="number" min="0" max="59" value="00"></label><label>Label (optional)<input maxlength="30"></label><button class="primary">Start timer</button></form></div>
    <div class="modeBody altMode" hidden><label>Alarm time<input type="time" value="08:00"></label><button class="primary">Set alarm</button><span>Only while this demo is open</span></div>
    <div class="modeBody altMode" hidden><strong>00:00.00</strong><button class="primary">Start</button><button>Reset</button></div>
    <div class="timerNotice" role="status" hidden><span></span><button>Dismiss</button></div>`;
  $('.timers .act-close').onclick=()=>show('now');
  const modes=all('.modes button');
  modes.forEach((b,i)=>b.onclick=()=>{
    modes.forEach(x=>x.setAttribute('aria-pressed',x===b));
    all('.modeBody').forEach((panel,j)=>panel.hidden=i!==j);
  });
  const list=$('.timerList'), form=$('.timerForm'), fields=all('input',form);
  let items=[], selected, alarm, startAt=null, elapsed=0, watchInterval;
  function notice(text){
    $('.timerNotice').hidden=false; $('.timerNotice span').textContent=text;
  }
  $('.timerNotice button').onclick=()=>$('.timerNotice').hidden=true;
  function add(name,seconds,running=true){
    selected={name,total:seconds,left:seconds*1000,end:running?Date.now()+seconds*1000:null};
    items.unshift(selected); rebuild();
  }
  function toggle(t){
    if(!t.left) t.left=t.total*1000;
    t.end=t.end?null:Date.now()+t.left;
    selected=t; refresh();
  }
  function rebuild(){
    list.replaceChildren();
    items.forEach(t=>{
      const row=document.createElement('div');
      row.innerHTML='<button>'+icon('timer')+'<span></span><time></time></button><button></button>'+btn('close','Remove timer');
      $('span',row).textContent=t.name;
      const [pick,run,remove]=all('button',row);
      pick.onclick=()=>{selected=t;refresh()};
      run.onclick=()=>toggle(t);
      remove.onclick=()=>{
        items=items.filter(x=>x!==t);
        if(selected===t) selected=items[0];
        rebuild();
      };
      t.row=row; list.append(row);
    });
    refresh();
  }
  function refresh(){
    for(const t of items){
      if(t.end){
        t.left=Math.max(0,t.end-Date.now());
        if(!t.left){t.end=null;notice('Done · '+t.name);}
      }
      t.row.classList.toggle('current',selected===t);
      $('time',t.row).textContent=time(Math.ceil(t.left/1000));
      t.action=t.end?'Pause':t.left===0?'Restart':t.left===t.total*1000?'Start':'Resume';
      $('button:nth-child(2)',t.row).textContent=t.action;
    }
    const t=selected;
    $('.dial small').textContent=t?.name||'No timers';
    $('.dial strong').textContent=time(t?Math.ceil(t.left/1000):0);
    $('.dial span').textContent=t?'of '+time(t.total):'Start below';
    $('.dial').style.setProperty('--left',t?100*t.left/(t.total*1000)+'%':'0%');
    $('.dialBtns .primary').textContent=t?.action||'Start';
    all('.dialBtns button').forEach(b=>b.disabled=!t);
  }
  $('.dialBtns .primary').onclick=()=>toggle(selected);
  $('.dialBtns .act-reset').onclick=()=>{selected.end=null;selected.left=selected.total*1000;refresh();};
  $('.dialBtns button:last-child').onclick=()=>{
    selected.left+=60000; selected.total+=60;
    if(selected.end) selected.end+=60000;
    refresh();
  };
  for(const n of [5,10,15,25,30]){
    const b=document.createElement('button');b.textContent=n+'m';
    b.onclick=()=>{fields[0].value=fields[2].value='00';fields[1].value=pad(n);};
    $('.presets').append(b);
  }
  form.onsubmit=e=>{
    e.preventDefault();
    const total=fields[0].value*3600+fields[1].value*60+Number(fields[2].value);
    if(!total) return notice('Choose a duration first.');
    add(fields[3].value.trim()||time(total)+' timer',total);
    list.scrollTop=0;
  };
  add('Tea',300,false);add('Deep work',1560,false);
  const [alarmPanel,watch]=all('.altMode');
  $('button',alarmPanel).onclick=()=>{
    const input=$('input',alarmPanel);
    if(!alarm && !input.value) return;
    if(alarm) alarm=null;
    else {
      const [h,m]=input.value.split(':');
      alarm=new Date();alarm.setHours(+h,+m,0,0);
      if(alarm<=new Date()) alarm.setDate(alarm.getDate()+1);
    }
    input.disabled=!!alarm;
    $('button',alarmPanel).textContent=alarm?'Cancel alarm':'Set alarm';
  };
  $('button',watch).onclick=e=>{
    if(startAt===null) startAt=performance.now();
    else {elapsed+=performance.now()-startAt;startAt=null;}
    syncWatch();
    e.currentTarget.textContent=startAt===null?'Resume':'Pause';
  };
  $('button:last-child',watch).onclick=()=>{
    startAt=null;elapsed=0;syncWatch();$('button',watch).textContent='Start';updateWatch();
  };
  function updateWatch(){
    const ms=elapsed+(startAt===null?0:performance.now()-startAt);
    $('strong',watch).textContent=time(Math.floor(ms/1000))+'.'+pad(Math.floor(ms/10)%100);
  }
  setInterval(()=>{
    if(document.hidden) return;
    if(playing && !$('#now').hidden) progress();
    if(!$('#time').hidden && items.some(t=>t.end)) refresh();
    if(alarm && alarm<=new Date()){ $('button',alarmPanel).click();notice('Alarm · '+$('input',alarmPanel).value); }
  },250);
  function syncWatch(){
    clearInterval(watchInterval);
    updateWatch();
    if(!document.hidden && !$('#time').hidden && !watch.hidden && startAt!==null)
      watchInterval=setInterval(updateWatch,40);
  }
  document.addEventListener('visibilitychange',syncWatch);
  $('.modes').addEventListener('click',syncWatch);

  const board=$('.board'), message=$('.draftLine span');
  const chunks=new Set(), pictures=new Map();
  function script(name){
    const s=document.createElement('script');
    s.src='reactions/'+name+'.js';
    s.onerror=()=>{chunks.delete(name);if(name==='catalog')board.textContent='Select Emoji again to retry.';};
    document.head.append(s);
  }
  window.islandPictures=data=>{
    for(const [key,value] of Object.entries(data)) pictures.set(key,'data:image/png;base64,'+value);
    all('[data-pic]',board).forEach(el=>{
      if(pictures.has(el.dataset.pic)) paint(el);
    });
  };
  function paint(el){
    const key=el.dataset.pic, n=Math.floor(key/80);
    if(pictures.has(key)){
      el.style.backgroundImage='url('+pictures.get(key)+')';el.textContent='';
    }else if(!chunks.has(n)){chunks.add(n);script(n);}
  }
  const lazy=new IntersectionObserver(entries=>{
    for(const entry of entries) if(entry.isIntersecting){paint(entry.target);lazy.unobserve(entry.target);}
  });
  function picture(item){
    const el=document.createElement('i');
    el.dataset.pic=item.id;el.textContent=item.glyph;
    lazy.observe(el);return el;
  }
  window.islandEmoji=rows=>{
    const catalog=rows.map(([group,glyph,name,words],id)=>({id,group,glyph,name,words:(name+' '+words).toLowerCase()}));
    const groups=['Recent',...new Set(catalog.map(x=>x.group))];
    const icons=['recent','emoji','🧑','🐶','🍎','🚗','⚽','💡','❤️','🏁','👋'];
    const tones=['','🏻','🏼','🏽','🏾','🏿'];
    const byGlyph=new Map(catalog.map(item=>[item.glyph,item]));
    let recent=[],group=1,tone=0,pinned=false,focus=0,results=[];
    board.innerHTML=`<div class="actTop">${brand}Emoji<div></div>${btn('pin','Keep open for multiple emoji')}${btn('close','Close picker')}</div>
    <label class="emojiSearch">${icon('search')}<input type="search" placeholder="Search emoji" aria-label="Search emoji"></label>
    <div class="categories"></div><div class="emojiScroll"><div class="groupName"></div><div class="emojiGrid"></div></div>
    <div class="selectedEmoji"><span aria-live="polite"></span><button>Enter　Insert</button></div>`;
    const query=$('.emojiSearch input'),grid=$('.emojiGrid'),tabs=$('.categories'),pin=$('.act-pin');
    function close(){board.hidden=true;$('.draftLine button:last-child').focus({preventScroll:true});}
    $('.board .act-close').onclick=close;
    pin.setAttribute('aria-pressed','false');
    pin.onclick=()=>{pinned=!pinned;pin.setAttribute('aria-pressed',pinned);};
    function insert(item){
      if(!item)return;
      if(message.textContent.length>40)message.textContent='Looks good!';
      message.textContent+=' '+item.glyph;
      recent=[item,...recent.filter(x=>x!==item)].slice(0,36);
      if(!pinned) close();
      else query.focus({preventScroll:true});
    }
    $('.selectedEmoji button').onclick=()=>insert(results[focus]);
    function choose(i,scroll=false){
      focus=Math.min(Math.max(0,i),results.length-1);
      const item=results[focus],cell=grid.children[focus],status=$('.selectedEmoji span');
      $('.active',grid)?.classList.remove('active');
      status.replaceChildren();
      if(!cell)return;
      cell.classList.add('active');
      if(scroll)cell.scrollIntoView({block:'nearest'});
      status.append(picture(item),document.createTextNode(item.name));
    }
    function render(){
      lazy.disconnect();
      const q=query.value.toLowerCase().trim();
      tabs.replaceChildren();grid.replaceChildren();
      icons.forEach((symbol,i)=>{
        const b=document.createElement('button');
        b.title=groups[i]||'Cycle skin tone';
        b.setAttribute('aria-label',b.title);
        b.setAttribute('aria-pressed',i===group&&!q);
        if(i<2)b.innerHTML=icon(symbol);
        else {
          const art=byGlyph.get(symbol+(i===10?tones[tone]:''));
          if(art)b.append(picture(art));else b.textContent=symbol;
        }
        b.onclick=()=>{
          if(i===10)tone=(tone+1)%tones.length;
          else {group=i;query.value='';}
          render();query.focus({preventScroll:true});
        };
        tabs.append(b);
      });
      results=!q && group===0 ? recent : catalog.filter(item=>{
        if(q ? !(item.glyph===q||q.split(/\s+/).every(word=>item.words.includes(word))) : item.group!==groups[group])return false;
        if(item.glyph===q)return true;
        if(item.name.includes('skin tone'))return tone>0&&item.glyph.includes(tones[tone])&&item.name.split('skin tone').length===2;
        return !tone||!byGlyph.has(item.glyph.replaceAll('️','')+tones[tone]);
      });
      if(q){
        const rank=x=>x.glyph===q||x.name===q?2:x.words.startsWith(q)?1:0;
        results.sort((a,b)=>rank(b)-rank(a));
      }
      if(!q && group===1 && recent.length){
        results=[...recent.slice(0,9),...results];
      }
      $('.groupName').textContent=results.length?(q?'Search results':group===1&&recent.length?'Recently used · '+groups[group]:groups[group]):(!group&&!q?'Your recent emojis will appear here.':'No matches. Try another word.');
      for(const [i,item] of results.entries()){
        const b=document.createElement('button');
        b.setAttribute('aria-label',item.name);b.title=item.name;b.tabIndex=-1;
        b.append(picture(item));b.onmouseenter=()=>choose(i);b.onclick=()=>insert(item);
        grid.append(b);
      }
      $('.emojiScroll').scrollTop=0;choose(0);
    }
    query.oninput=render;
    board.onkeydown=e=>{
      if(e.key==='Escape'){e.preventDefault();close();return;}
      if(e.target!==query)return;
      const cols=getComputedStyle(grid).gridTemplateColumns.split(' ').length;
      const delta={ArrowLeft:-1,ArrowRight:1,ArrowUp:-cols,ArrowDown:cols}[e.key];
      if(delta){e.preventDefault();choose(focus+delta,true);}
      if(e.key==='Enter') insert(results[focus]);
    };
    render();
    tabs.closest('.landscape').querySelector('[aria-controls=emotes]').addEventListener('click',()=>{query.value='';render();});
  };
  $('.draftLine button').onclick=()=>message.textContent='Looks good!';
  const reopen=document.createElement('button');
  reopen.textContent='Open emoji';reopen.onclick=()=>{board.hidden=false;$('.emojiSearch input')?.focus({preventScroll:true});};
  $('.draftLine').append(reopen);
  tabs.addEventListener('click',e=>{
    const name=e.target.getAttribute('aria-controls');
    if(!name)return;
    if(name==='emotes'){
      board.hidden=false;
      if(!chunks.has('catalog')){board.textContent='Loading emoji…';chunks.add('catalog');script('catalog');}
    }
    if(name==='now')progress();
    if(name==='time')refresh();
    syncWatch();
    const panel=$('.landscape figure:not([hidden]) .activity');
    if(!matchMedia('(prefers-reduced-motion: reduce)').matches)
      panel.animate([{opacity:.35,transform:'scale(.93)'},{opacity:1,transform:'none'}],{duration:320,easing:'cubic-bezier(.2,.8,.2,1)'});
  });
})();

