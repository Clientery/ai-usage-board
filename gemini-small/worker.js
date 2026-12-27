'use strict';
const role=chrome.runtime.getManifest().name.includes('小号')?'small':'main';
const endpoint='http://127.0.0.1:31867/api/gemini/'+role;
const usage='https://gemini.google.com/usage';
const isUsageUrl=u=>/^https:\/\/gemini\.google\.com\/(?:u\/0\/)?usage(?:[/?#]|$)/.test(u||'');
const CREATED_KEY='createdTab';
let busy=false,memCreated=null;
function status(code,color){
  chrome.action.setBadgeText({text:code});
  chrome.action.setBadgeBackgroundColor({color});
}
function hasSessionStorage(){
  return Boolean(chrome.storage && chrome.storage.session);
}
async function getCreated(){
  if(hasSessionStorage()){
    try{
      const data=await chrome.storage.session.get(CREATED_KEY);
      if(data && data[CREATED_KEY])return data[CREATED_KEY];
      return null;
    }catch{}
  }
  return memCreated;
}
async function setCreated(rec){
  memCreated=rec;
  if(hasSessionStorage()){
    try{await chrome.storage.session.set({[CREATED_KEY]:rec});}catch{}
  }
}
async function clearCreated(id){
  if(id!==undefined){
    const rec=await getCreated();
    if(!rec || rec.id!==id)return;
  }
  memCreated=null;
  if(hasSessionStorage()){
    try{await chrome.storage.session.remove(CREATED_KEY);}catch{}
  }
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
  const rec=await getCreated();
  if(!rec || (id!==undefined && id!==rec.id))return;
  const targetId=rec.id;
  await clearCreated(targetId);
  try{
    const tab=await chrome.tabs.get(targetId);
    if(tab && !tab.active && isUsageUrl(tab.url || tab.pendingUrl)){
      await chrome.tabs.remove(targetId);
    }
  }catch{}
}
chrome.runtime.onMessage.addListener((message,sender,reply)=>{
  if(sender.id!==chrome.runtime.id || !sender.tab || sender.frameId!==0 ||
    !isUsageUrl(sender.url)||!message.data)return;
  const d=message.data;
  if(!d.five||!d.week)return;
  const pick=x=>({pct:x.pct,reset:x.reset});
  send({at:d.at,five:pick(d.five),week:pick(d.week)})
    .then(s=>status(s==='saved'?'✓':'?', '#128976')).catch(()=>status('!','#AD5F1B'))
    .finally(()=>{reply({done:true});release(sender.tab.id);});
  return true;
});
async function update(force=false){
  if(busy)return;busy=true;
  try{
    const rec=await getCreated();
    if(rec){
      if(Date.now()-rec.at<25000)return;
      await release(rec.id);
    }
    const reply=await send();
    if(reply!=='refresh' && !force)return;
    let target=null;
    if(chrome.windows && chrome.windows.getAll){
      const wins=await chrome.windows.getAll({windowTypes:['normal']});
      const open=(wins||[]).filter(w=>w && w.type==='normal' && w.state!=='minimized');
      if(!open.length && !force)return;
      target=open.find(w=>!w.focused) || open[0] || null;
    }else if(!force){
      return;
    }
    const params=target ? {windowId:target.id,url:usage,active:false} : {url:usage,active:false};
    const tab=await chrome.tabs.create(params);
    await setCreated({id:tab.id,at:Date.now()});
    status('…','#45648B');
    chrome.alarms.create('quota_cleanup',{when:Date.now()+25000});
  }catch{status('','#45648B');}
  finally{busy=false;}
}
chrome.tabs.onActivated.addListener(t=>{clearCreated(t.tabId);});
chrome.tabs.onRemoved.addListener(id=>{clearCreated(id);});
chrome.action.onClicked.addListener(()=>update(true));
chrome.alarms.onAlarm.addListener(a=>{
  if(a.name==='quota')update();
  else if(a.name==='quota_cleanup')getCreated().then(rec=>{if(rec){status('?','#AD5F1B');return release(rec.id);}});
});
function start(){chrome.alarms.create('quota',{periodInMinutes:5});}
chrome.runtime.onInstalled.addListener(start);
chrome.runtime.onStartup.addListener(start);
