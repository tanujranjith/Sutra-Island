let port, chosen=0, audible=[], generation=0;
const browser=navigator.userAgent.includes("Edg/")?"edge":"chrome";
async function refresh(){
  const serial=++generation;
  const tabs=await chrome.tabs.query({audible:true});
  if(serial!==generation)return;
  const current=[];
  for(const t of tabs){
    if(t.incognito||t.mutedInfo?.muted||!/^https?:/.test(t.url||"")) continue;
    const previous=audible.find(x=>x.id===t.id);
    current.push({host:new URL(t.url).hostname,id:t.id,start:previous?.start||Date.now()});
  }
  audible=current.sort((a,b)=>b.start-a.start);
  if(!audible.some(x=>x.id===chosen))chosen=0;
  const tab=audible.find(x=>x.id===chosen)||audible[0];
  if(!port && tab){
    const channel=chrome.runtime.connectNative("com.sutra.island.media");
    port=channel;
    channel.onDisconnect.addListener(()=>{void chrome.runtime.lastError;if(port===channel)port=null;});
    channel.onMessage.addListener(async ({focus})=>{
      const item=audible.find(x=>x.id===focus);
      if(!item)return;
      const t=await chrome.tabs.get(focus);
      if(!t.incognito&&t.audible&&new URL(t.url).hostname===item.host){
        await chrome.tabs.update(focus,{active:true});
        await chrome.windows.update(t.windowId,{focused:true});
      }
    });
  }
  if(port && !tab){port.disconnect();port=null;}
  else if(port)port.postMessage({browser,host:tab.host,id:tab.id});
}
chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
  if(msg.list)reply(audible);
  else {chosen=msg.pin;refresh();reply(true);}
});
chrome.tabs.onUpdated.addListener((id,c)=>{if("audible" in c||"mutedInfo" in c||"url" in c&&audible.some(x=>x.id===id))refresh();});
chrome.tabs.onRemoved.addListener(()=>refresh());
chrome.alarms.create("refresh",{periodInMinutes:1});
chrome.alarms.onAlarm.addListener(refresh);
refresh();
