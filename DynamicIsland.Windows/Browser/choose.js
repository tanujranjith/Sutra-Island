chrome.runtime.sendMessage({list:true}, tabs=>{
  for(const tab of [{id:0,host:"Automatic"},...tabs]){
    const b=document.createElement("button");
    b.textContent=tab.host;
    b.onclick=()=>chrome.runtime.sendMessage({pin:tab.id},()=>window.close());
    document.body.append(b);
  }
});
