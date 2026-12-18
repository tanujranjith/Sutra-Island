// Simulated Chrome APIs. No access to the user's browser.
const vm = require("node:vm");
const fs = require("node:fs");
const assert = require("node:assert/strict");
const event = () => ({addListener(fn){this.fire=fn}});
const frames = [];
let tabs = [], focused;
const channel = {onDisconnect:event(), onMessage:event(), disconnect(){frames.push(null)}, postMessage(m){frames.push(m)}};
const chrome = {
  runtime:{connectNative:()=>channel,onMessage:event()},
  alarms:{create(){},onAlarm:event()},
  tabs:{onUpdated:event(),onRemoved:event(),query:async()=>tabs,get:async id=>tabs.find(t=>t.id===id),update:async id=>focused=id},
  windows:{update:async()=>{}}
};
const ctx = vm.createContext({chrome,navigator:{userAgent:"Chrome"},URL});
vm.runInContext(fs.readFileSync(__dirname+"/../DynamicIsland.Windows/Browser/worker.js","utf8"),ctx);
(async()=>{
  tabs=[{id:1,url:"https://music.apple.com/us/private?q=123",audible:true},
        {id:2,url:"https://example.com",incognito:true},{id:3,url:"https://example.com",mutedInfo:{muted:true}}];
  await ctx.refresh();
  assert.equal(JSON.stringify(frames.at(-1)),JSON.stringify({browser:"chrome",host:"music.apple.com",id:1}));
  await new Promise(resolve=>setTimeout(resolve,5));
  tabs.push({id:4,url:"https://www.youtube.com/watch?v=abc",audible:true});
  await ctx.refresh();
  assert.equal(frames.at(-1).host,"www.youtube.com");
  chrome.runtime.onMessage.fire({pin:1},null,()=>{});
  await ctx.refresh();
  assert.equal(frames.at(-1).id,1);
  await channel.onMessage.fire({focus:1});
  assert.equal(focused,1);
  tabs=[];
  await ctx.refresh();
  assert.equal(frames.at(-1),null);
  console.log("Audible, private, muted, last-started, pin, focus and disconnect checks passed.");
})();
