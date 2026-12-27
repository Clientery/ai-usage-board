'use strict';
const {time}=require('./common');
const base='https://didcodexreset.com/openapi/v1/';
const stamp=r=>[r?.completedAt,r?.effectiveAt,r?.announcedAt].map(time).find(Number.isFinite);
function scheduled(r,now){
  if(!r || r.kind!=='reset_scheduled' || r.resetType!=='global' || r.scheduleState!=='pending' ||
     r.author?.handle!=='thsottiaux' || r.source?.origin!=='x')return null;
  const id=/^https:\/\/x\.com\/thsottiaux\/status\/(\d{15,24})$/.exec(r.source.url)?.[1];
  if(!id)return null;
  const limit=r.scheduleConstraint==='deadline';
  const at=time(limit?(r.scheduleWindow?.endAt || r.effectiveAt):r.effectiveAt);
  if(!Number.isFinite(at)||at<now || at>now+90*86400000)return null;
  const plans=Array.isArray(r.scope?.plans)?r.scope.plans:[];
  const plan=plans.includes('all')?'全部套餐':plans.length===1 && plans[0]==='plus'?'Plus':
    plans.length===1 && plans[0]==='pro'?'Pro':'适用范围待确认';
  return {id,at,plan,limit,posted:time(r.announcedAt)||null};
}
function digest(status,records,now){
  const times=new Map();
  for (const item of records||[]){
    const t=stamp(item);
    if (item?.kind!=='reset_completed'||item.resetType!=='global'||!t||t>now||t<now-30*86400000) continue;
    times.set(item.signalId||item.id||t,t);
  }
  const last=status.latestGlobal?.kind==='reset_completed'?stamp(status.latestGlobal):null;
  return {checkedAt:now,next:scheduled(status.nextScheduled,now),latest:last&&last<=now?last:null,count:records?times.size:null};
}
async function json(suffix){
  // 只访问固定的公开公告源，不拼接账号、用量或本地参数，不携带 Cookie，不接受重定向。
  const res=await fetch(base+suffix,{method:'GET',redirect:'error',credentials:'omit',
    headers:{Accept:'application/json'},signal:AbortSignal.timeout(5500)});
  if(!res.ok)throw Error();
  let length=0;const pieces=[];
  for await (const chunk of res.body){
    length+=chunk.length;if(length>512*1024)throw Error();
    pieces.push(chunk);
  }
  const parsed=JSON.parse(Buffer.concat(pieces).toString('utf8'));
  if(!parsed?.ok || !parsed?.data)throw Error();
  return parsed.data;
}
async function history(now){
  const records=[];
  for(let page=1;page<=3;page++){
    const d=await json('records?kind=reset_completed&page='+page+'&pageSize=10');
    if(!Array.isArray(d.items))throw Error();
    records.push(...d.items);
    if(!d.hasNext || stamp(d.items.at(-1))<now-30*86400000)return records;
  }
  return null;
}
async function notice(){
  const now=Date.now();
  const [status,records]=await Promise.all([json('status'),history(now).catch(()=>null)]);
  if(!Object.hasOwn(status,'nextScheduled')||!Object.hasOwn(status,'latestGlobal'))throw Error();
  return digest(status,records,now);
}
module.exports={scheduled,digest,notice};
