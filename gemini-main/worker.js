'use strict';
const role=chrome.runtime.getManifest().name.includes('小号')?'small':'main';
const endpoint='http://127.0.0.1:31867/api/gemini/'+role;
const usage='https://gemini.google.com/usage';
let busy=false,created=null;
function status(code,color){
  chrome.action.setBadgeText({text:code});
  chrome.action.setBadgeBackgroundColor({color});
}
async function send(data){
  const request={method:'POST',credentials:'omit',redirect:'error',cache:'no-store',
    signal:AbortSignal.timeout(4000),headers:{'X-Ledger':'gemini-usage-v1'}};
  if(data)request.body=JSON.stringify(data);
  const r=await fetch(endpoint,request);
  if(!r.ok)throw Error();
  return r.text();
}
async function release(id){
  if(!id||id!==created)return;
  created=null;
  try{
    const tab=await chrome.tabs.get(id);
    if(!tab.active && tab.url===usage)await chrome.tabs.remove(id);
  }catch{}
}
chrome.runtime.onMessage.addListener((message,sender,reply)=>{
  if(sender.id!==chrome.runtime.id || !sender.tab || sender.frameId!==0 ||
    !/^https:\/\/gemini\.google\.com\/(?:u\/0\/)?usage\/?$/.test(sender.url||'')||!message.data)return;
  const d=message.data;
  if(!d.five||!d.week)return;
  const pick=x=>({pct:x.pct,reset:x.reset});
  send({at:d.at,five:pick(d.five),week:pick(d.week)})
    .then(s=>status(s==='saved'?'✓':'?', '#128976')).catch(()=>status('!','#AD5F1B'))
    .finally(()=>{reply({done:true});release(sender.tab.id);});
  return true;
});
async function update(force=false){
  if(busy || created!==null)return;busy=true;
  try{
    const reply=await send();
    if(reply!=='refresh' && !force)return;
    const tab=await chrome.tabs.create({url:usage,active:false});
    created=tab.id;const id=created;
    status('…','#45648B');
    setTimeout(()=>{if(created===id){status('?', '#AD5F1B');release(id);}},23000);
  }catch{status('','#45648B');}
  finally{busy=false;}
}
chrome.tabs.onActivated.addListener(t=>{if(t.tabId===created)created=null;});
chrome.tabs.onRemoved.addListener(id=>{if(id===created)created=null;});
chrome.action.onClicked.addListener(()=>update(true));
chrome.alarms.onAlarm.addListener(a=>{if(a.name==='quota')update();});
function start(){chrome.alarms.create('quota',{periodInMinutes:5});update();}
chrome.runtime.onInstalled.addListener(start);
chrome.runtime.onStartup.addListener(start);
