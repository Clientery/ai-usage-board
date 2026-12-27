'use strict';
function dateFor(text,now){
  let t=text.replace(/\s+/g,'');
  const m=t.match(/(?:重置时间[:：]?|重置于|重設時間[:：]?|重設於)(?:(\d{1,2})月(\d{1,2})日)?(上午|下午|晚上)?(\d{1,2}):(\d{2})/);
  if(!m)return null;
  const base=new Date(now);
  let h=Number(m[4]);
  if(m[3])h=h%12+(m[3]==='上午'?0:12);
  if(h>23 || +m[5]>59)return null;
  const date=new Date(base.getFullYear(),m[1]?+m[1]-1:base.getMonth(),m[2]?+m[2]:base.getDate(),h,+m[5]);
  if(date.getTime()<now-60000){
    if(m[1])date.setFullYear(date.getFullYear()+1);
    else date.setDate(date.getDate()+1);
  }
  return date.getTime();
}
function percentRow(text,now){
  if(text.length>200)return null;
  const m=text.match(/(?:已使用|已用|使用了|已用量)\s*(\d{1,3}(?:\.\d+)?)\s*%|(\d{1,3}(?:\.\d+)?)\s*%\s*(?:used|已使用|已用)/i);
  if(!m)return null;
  const used=Number(m[1]??m[2]);
  if(used>100)return null;
  return {pct:Math.round((100-used)*100)/100,reset:dateFor(text,now)};
}
function readQuota(root,now){
  for(const label of root.querySelectorAll('li strong')){
    if(label.closest('nav,aside,header') || !/^(当前用量|当前使用量|目前用量|Current usage)$/i.test(label.innerText.trim()))continue;
    const box=label.closest('ul');
    if(!box)continue;
    const current=label.closest('li');
    const weekly=Array.from(box.children).find(row=>row.tagName==='LI' && /^(每周限额|每周上限|每週上限|Weekly limit)/i.test(row.innerText.trim()));
    if(!current||!weekly)continue;
    const five=percentRow(current.innerText,now),week=percentRow(weekly.innerText,now);
    if(five&&week)return {at:now,five,week};
  }
  return null;
}
if(typeof module!=='undefined')module.exports={dateFor,percentRow,readQuota};
else if(top===self && location.origin==='https://gemini.google.com' && /^\/(?:u\/0\/)?usage\/?$/.test(location.pathname)){
  let attempts=0;
  const poll=()=>{
    if(!/^\/(?:u\/0\/)?usage\/?$/.test(location.pathname))return;
    const data=readQuota(document,Date.now());
    if(data){chrome.runtime.sendMessage({data}).catch(()=>{});return;}
    if(++attempts<25)setTimeout(poll,650);
  };
  poll();
}
