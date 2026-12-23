(function(){
  const key='sutra-analytics-consent';
  let choice=null;
  try{choice=localStorage.getItem(key)}catch(e){}
  const live=location.origin==='https://tanujranjith.github.io' && /^\/Sutra-Island\/site\/(?:index\.html)?$/.test(location.pathname);
  function start(){
    if(!live || window.sutraAnalyticsStarted)return;
    window.sutraAnalyticsStarted=true;
    window.dataLayer=window.dataLayer||[];
    window.gtag=function(){window.dataLayer.push(arguments)};
    window.gtag('js',new Date());
    window.gtag('config','G-859VEG68NC',{allow_google_signals:false,allow_ad_personalization_signals:false,page_title:'Sutra Island: a free, open-source Dynamic Island for Windows',page_location:'https://tanujranjith.github.io/Sutra-Island/site/'});
    const script=document.createElement('script');
    script.async=true;script.src='https://www.googletagmanager.com/gtag/js?id=G-859VEG68NC';document.head.append(script);
  }
  function set(value){
    try{localStorage.setItem(key,value)}catch(e){}
    if(value==='yes')start();
    if(value==='no' && window.sutraAnalyticsStarted){location.reload();return}
    document.querySelector('.consent-panel')?.remove();
  }
  function open(){
    if(document.querySelector('.consent-panel'))return;
    const panel=document.createElement('section');
    panel.className='consent-panel';panel.setAttribute('aria-label','Analytics preferences');
    panel.innerHTML='<div><strong>Analytics preferences</strong><p>We use Google Analytics to understand visits to our website. You can choose whether to allow it. Your choice is stored in this browser.</p><a href="privacy/">Privacy and cookies</a></div><div class="consent-actions"><button type="button" data-choice="no">Reject analytics</button><button type="button" data-choice="yes">Allow analytics</button></div>';
    document.body.append(panel);
    panel.querySelectorAll('button').forEach(b=>b.onclick=()=>set(b.dataset.choice));
  }
  window.sutraConsent=open;
  if(choice==='yes')start();
  if(live&&!choice)document.addEventListener('DOMContentLoaded',open);
})();
