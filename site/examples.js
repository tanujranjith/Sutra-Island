(() => {
  const find = s => document.querySelector(s);
  const demo = find('.setupDemo');
  const island = find('.previewIsland');
  const presets = [['Pill',230,44,22],['Minimal',210,54,20],['Balanced',230,62,22],['Roomy',260,70,26]];
  const colors = ['#D0A3FF','#DF91EC','#95A2FF','#90E6E7','#ABDE94','#FFE789','#FF9B88','#FF94BF'];
  const names = ['Lilac','Orchid','Indigo','Aqua','Green','Yellow','Coral','Pink'];
  const [width,height,notch,eq,black] = demo.querySelectorAll('input');
  let radius=22;
  function resize(){
    const scale=Math.min(1.36,(demo.clientWidth-22)/360);
    island.style.setProperty('--scale',scale);
    island.style.width=width.value*scale+'px';
    island.style.height=height.value*scale+'px';
    island.style.setProperty('--radius',Math.min(radius,height.value/2)*scale+'px');
    const edge=Math.min(14,width.value*.07);
    island.style.paddingInline=edge*scale+'px';
    island.style.gap=7*scale+'px';
    island.style.fontSize=scale*13+'px';
    find('.setupCover').style.width=Math.min(height.value-12,48,width.value*.48)*scale+'px';
    find('.setupClock').hidden=width.value<140;
    find('.songInfo').hidden=width.value<110;
    find('.miniBars').hidden=!eq.checked || width.value<195;
    island.classList.toggle('atTop',notch.checked);
    island.classList.toggle('oled',black.checked);
    for(const el of [width,height]) el.nextElementSibling.textContent=el.value+'px';
    [...find('.shapes').children].forEach((b,i)=>{
      const [,w,h,r]=presets[i];
      b.setAttribute('aria-pressed',+width.value===w && +height.value===h && radius===r);
    });
  }
  for(const [name,w,h,r] of presets){
    const b=document.createElement('button');
    b.innerHTML='<i></i>'+name;
    b.firstChild.style.cssText='width:'+w/6+'px;height:'+h/6+'px;border-radius:'+r/6+'px';
    b.onclick=()=>{width.value=w;height.value=h;radius=r;resize();};
    find('.shapes').append(b);
  }
  colors.forEach((color,i)=>{
    const b=document.createElement('button');
    b.title=names[i];b.setAttribute('aria-label',names[i]);
    b.style.setProperty('--swatch',color);
    b.onclick=()=>{
      demo.style.setProperty('--tint',color);
      demo.querySelectorAll('.tints button').forEach(x=>x.setAttribute('aria-pressed',x===b));
    };
    find('.tints').append(b);
  });
  function reset(){
    notch.checked=eq.checked=black.checked=false;
    find('.shapes button').click();find('.tints button').click();
  }
  find('.prefHead button').onclick=reset;
  demo.addEventListener('input',resize);
  new ResizeObserver(resize).observe(demo);
  function clock(){
    find('.setupClock time').textContent=new Date().toLocaleTimeString('en-US',{hour:'numeric',minute:'2-digit'}).split(' ')[0];
  }
  clock();setInterval(clock,30000);reset();

  const sheet=find('.sheet'),action=find('.sheetAction');
  const bubble=find('.askBubble'),reply=find('.askReply div');
  const original=[bubble.textContent,reply.innerHTML,action.innerHTML];
  let step=0;
  const motion=matchMedia('(prefers-reduced-motion: reduce)');
  let reveal,answer;
  function review(){
    clearTimeout(reveal);
    answer?.cancel();
    sheet.classList.remove('scanning','reviewed');
    if(motion.matches || step===1){
      sheet.classList.add('reviewed');
      return;
    }
    sheet.classList.add('scanning');
    reveal=setTimeout(()=>sheet.classList.add('reviewed'),580);
    answer=find('.askReply').animate([{opacity:0,transform:'translateY(5px)'},{opacity:1,transform:'none'}],{delay:700,duration:330,fill:'backwards',easing:'ease-out'});
  }
  const observer=new IntersectionObserver(([entry])=>{
    if(entry.isIntersecting){observer.disconnect();review();}
  },{threshold:.54});
  observer.observe(find('.sheetDemo'));
  motion.addEventListener('change',()=>{if(motion.matches)review();});
  action.onclick=()=>{
    observer.disconnect();
    step=(step+1)%3;
    sheet.classList.toggle('corrected',step!==0);
    find('.formula code').textContent=step?'=SUM(B2:B5)':'=SUM(B2:B4)';
    find('.sheet tbody tr:last-child td:last-child').textContent=step?'$374':'$350';
    if(step===1){
      action.innerHTML='Ask again · Is the total right now? <span aria-hidden="true">↑</span>';
    }else if(step===2){
      bubble.textContent='Is the total right now?';
      reply.textContent='Yes. B2 through B5 now includes all four expenses. $84 + $210 + $56 + $24 comes to $374.';
      action.innerHTML='Replay example <span>↺</span>';
    }else{
      [bubble.textContent,reply.innerHTML,action.innerHTML]=original;
    }
    review();
  };
})();
