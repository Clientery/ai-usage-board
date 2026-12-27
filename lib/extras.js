'use strict';
const fs=require('node:fs/promises');
const path=require('node:path');
const {day,time,nonneg,checkPath,roots}=require('./common');
const collectAgy=require('./antigravity').provider();
const web=require('./web-usage');
// 可选的本机 Flow 插件状态文件路径，可通过 LEDGER_FLOW_STATE 环境变量配置。
const stateFile = process.env.LEDGER_FLOW_STATE || '';

// 过滤插件文件。只接受根对象 account 内的三个标量，不解码名称、地址、任务或其他字符串。
function flowMeter(bytes) {
  let i=0;
  const spaces=()=>{while([9,10,13,32].includes(bytes[i]))++i;};
  function string(){
    const p=i++;
    while(i<bytes.length){
      if (bytes[i]===92)i+=2;
      else if(bytes[i++]===34)return bytes.subarray(p,i);
    }
    throw Error();
  }
  function skip(){
    let depth=0;
    while(i<bytes.length){
      const b=bytes[i];
      if (b===34){string();if(!depth)return;continue;}
      if(!depth && [44,125,93].includes(b))return;
      i++;
      if(b===123||b===91)depth++;
      if((b===125||b===93)&& --depth===0)return;
    }
    throw Error();
  }
  const row={};
  function read(level){
    if(bytes[i++]!==123)throw Error();
    spaces();
    while(bytes[i]===34){
      const key=string();spaces();if(bytes[i++]!==58)throw Error();spaces();
      if(!level && key.equals(Buffer.from('"account"')) && bytes[i]===123)read(1);
      else if(level && key.equals(Buffer.from('"credits"')) && bytes[i]>=48 && bytes[i]<=57){
        let n=0;
        while(bytes[i]>=48 && bytes[i]<=57)n=10*n+bytes[i++]-48;
        if(nonneg(n))row.credits=n;
      }else if(level && bytes[i]===34 && (key.equals(Buffer.from('"creditsResetAt"')) || key.equals(Buffer.from('"lastSyncedAt"')))){
        const s=string().subarray(1,-1);
        if(s.length<=40 && s.every(b=>b>=48&&b<=57 || [84,90,43,45,46,58].includes(b))) {
          let t=time(s.toString('ascii'));
          if(Number.isFinite(t))row[key.equals(Buffer.from('"creditsResetAt"'))?'reset':'at']=t;
        }
      }else skip();
      spaces();if(bytes[i]!==44)break;
      i++;spaces();
    }
    if(bytes[i++]!==125)throw Error();
  }
  try{spaces();read(0);return nonneg(row.credits)?row:null;}catch{return null;}
}
let previous;
async function flow(){
  if (!stateFile) return null;
  try{
    await checkPath(stateFile);
    const s=await fs.stat(stateFile);
    if(s.size>32*1024*1024)return null;
    const id=[s.size,s.mtimeMs].join('/');
    if(previous?.id===id)return previous.row;
    const row=flowMeter(await fs.readFile(stateFile));
    if(row)previous={id,row};
    return row;
  }catch{return null;}
}

// 可选的本地按日计量导出，每个日期和渠道以最后一个完整日累计为准。禁止按积分或字节推算。
const names=['agy','main','small'];
function parseMeters(raw){
  const days=new Map(),quotas={};
  for(const line of raw.split('\n')){
    if(line.length>1024 || !line.trim())continue;
    try{
      const r=JSON.parse(line);
      if(!names.includes(r.channel))continue;
      const date=r.date;
      if(typeof date==='string' && /^\d{4}-\d\d-\d\d$/.test(date) &&
         day(Date.parse(date+'T00:00:00+08:00'))===date &&
         [r.input,r.output].every(nonneg)&&nonneg(r.input+r.output)){
        const {channel,input,output}=r;
        days.set(channel+date,{channel,date,input,output,total:input+output,
          cached:nonneg(r.cached)&&r.cached<=input?r.cached:null});
      }
      const at=time(r.at);
      if(!Number.isFinite(at) || r.channel==='agy')continue;
      if(Number.isFinite(r.pct)&&r.pct>=0&&r.pct<=100&&at>(quotas[r.channel]?.at||0)){
        quotas[r.channel]={pct:r.pct,at,reset:time(r.reset)||null};
      }
    }catch{}
  }
  return {days:[...days.values()],quotas};
}
async function localMeters(){
  const file=path.join(roots.data,'channel-meters.jsonl');
  try{
    await checkPath(file);
    if((await fs.stat(file)).size<=4000000)return parseMeters(await fs.readFile(file,'utf8'));
  }catch{}
  return {days:[],quotas:{}};
}
function ranges(codex,extra,now,modelDays=[]){
  return [1,7,30,0].map(n=>{
    function row(channel,entries){
      const filtered=entries.filter(r=>r.date<=day(now)&&(!n||r.date>=day(now-(n-1)*86400000)));
      if(!filtered.length && channel!=='codex')return null;
      const result={input:0,output:0,total:0,cached:0,thinking:0,calls:0,days:new Set(filtered.map(r=>r.date)).size};
      for(const entry of filtered){
        result.thinking+=entry.thinking||0;
        result.calls+=entry.calls||0;
        for(const field of ['input','output','total'])result[field]+=entry[field];
        if(entry.cached==null)result.cached=null;
        else if(result.cached!==null)result.cached+=entry.cached;
      }
      return result;
    }
    const rows=[codex?row('codex',codex):null,...names.map(k=>row(k,extra.filter(d=>d.channel===k)))];
    function byModel(days){
      const groups=new Map();
      for(const d of days){
        const id=d.model||'unattributed';
        if(!groups.has(id))groups.set(id,[]);
        groups.get(id).push(d);
      }
      const result=[];
      for(const [model,entries] of groups){
        const r=row('model',entries);
        if(r)result.push({...r,model});
      }
      const rank=id=>id==='unattributed'||id==='other'?2:id==='codex-auto-review'?1:0;
      return result.sort((a,b)=>rank(a.model)-rank(b.model) || b.total-a.total || a.model.localeCompare(b.model));
    }
    const models=byModel(extra.filter(x=>x.channel==='agy')),codexModels=byModel(modelDays);
    return {range:n,rows,models,codexModels,reported:rows.filter(Boolean).length,total:rows.reduce((sum,x)=>sum+(x?.total||0),0)};
  });
}
async function panelExtra(packet) {
  const [credits,m,ag,main,small]=await Promise.all([flow(),localMeters(),collectAgy().catch(()=>null),web.read('main'),web.read('small')]);
  const records=mergeAgy(m.days,ag?.days||[]);
  const imported=ag?{files:ag.files,calls:ag.calls,empty:ag.empty,pending:ag.pending,skipped:ag.skipped+ag.invalid,hit:ag.hits}:null;
  const result={flow:credits,limits:packet.value?.limits||{},quotas:m.quotas,mainWeb:main,smallWeb:small,imported,
    ranges:ranges(packet.value?.days,records,packet.at,packet.value?.modelDays)};
  if(!ag||ag.skipped||ag.invalid||ag.pending)result.state='partial';
  return result;
}
function mergeAgy(manual,auto){
  const dates=new Set(auto.map(a=>a.date));
  return [...manual.filter(r=>r.channel!=='agy'||!dates.has(r.date)),...auto];
}
module.exports={flowMeter,flow,parseMeters,ranges,panelExtra,mergeAgy};
