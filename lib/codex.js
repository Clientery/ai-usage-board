'use strict';
const fs = require('node:fs');
const path = require('node:path');
const {createHash} = require('node:crypto');
const {modelId}=require('./model-id');
const {day,time,nonneg,roots,filesIn,checkPath,indexed} = require('./common');
const keys = ['input','cached','output','thinking','total'];
function zero() { return {input:0,cached:0,output:0,thinking:0,total:0}; }
function add(a,b) { for (const k of keys) a[k] += b[k]; return a; }
const fields = {
  input_tokens: 'input', cached_input_tokens: 'cached', cache_read_input_tokens:'cached',
  output_tokens:'output', reasoning_output_tokens:'thinking', thinking_tokens:'thinking', total_tokens:'total'
};
const event = Buffer.from('"token_count"'), record = Buffer.from('"token_usage_record"');
const selected = new Map(Object.keys(fields).concat([
  'timestamp','ordinal','type','payload','info','usage','token_usage','total_token_usage','last_token_usage',
  'rate_limits','primary','secondary','limit_id','used_percent','window_minutes','resets_at',
  'model','model_name','model_slug','model_id','effective_model'
]).map(k=>[k,Buffer.from('"'+k+'"')]));
const types = ['event_msg','token_count','token_usage_record'].map(k=>[k,Buffer.from('"'+k+'"')]);

// 无通用 JSON 反序列化。只有计量事件走到字段提取器，其他行按换行字节跳过。
// 比对固定键名，不把未知键、字符串值或整行转为文字。未知对象整块跳过。
function meter(line) {
  const header = line.subarray(0,512);
  if (!header.includes(event) && !header.includes(record)) return;
  let pos = 0;
  function ws() { while (line[pos]===32 || line[pos]===9 || line[pos]===13) pos++; }
  function expect(c) { ws(); if (line[pos++]!==c) throw Error(); }
  function quoted() {
    expect(34);
    const start = pos-1;
    for (;;) {
      const end=line.indexOf(34,pos);
      if (end<0) throw Error();
      pos=end+1;
      let n=end-1;
      while (n>=start && line[n]===92) n--;
      if ((end-1-n)%2===0) return line.subarray(start,pos);
    }
  }
  function skip() {
    let depth=0;
    while (pos<line.length) {
      const c=line[pos];
      if (c===34) { quoted(); if (!depth) return; continue; }
      if (!depth && (c===44 || c===125 || c===93)) return;
      ++pos;
      if (c===123 || c===91) depth++;
      if ((c===125 || c===93) && --depth===0) return;
    }
    throw Error();
  }
  function object(level) {
    const out=Object.create(null);
    expect(123); ws();
    while (line[pos]!==125) {
      const key=quoted();
      let name;
      for (const [label,bytes] of selected) if (bytes.equals(key)) {name=label;break;}
      expect(58); ws();
      if (level==='root' && name==='timestamp' && line[pos]===34) {
        const raw=quoted().subarray(1,-1);
        if (raw.length<=40 && raw.every(b=>(b>=48 && b<=57) || [43,45,46,58,84,90].includes(b)))
          out.at=time(raw.toString('ascii'));
      } else if ((level==='root' || level==='payload') && name==='type' && line[pos]===34) {
        const raw=quoted();
        out.type=types.find(([,b])=>b.equals(raw))?.[0];
        if (!out.type || (level==='payload' && out.type==='event_msg')) return null;
      } else if (name && ['model','model_name','model_slug','model_id','effective_model'].includes(name) &&
                 ['root','payload','info','usage','token_usage','counts'].includes(level) && line[pos]===34) {
        const id=modelId(quoted().subarray(1,-1));
        if(id && (!out.model||name==='effective_model'))out.model=id;
      } else if (level==='rate_limits' && name==='limit_id' && line[pos]===34) {
        out.codex=quoted().equals(Buffer.from('"codex"'));
      } else if ((level==='primary'||level==='secondary') &&
          ['used_percent','window_minutes','resets_at'].includes(name) && line[pos]>=48 && line[pos]<=57) {
        const first=pos;
        while ((line[pos]>=48 && line[pos]<=57) || line[pos]===46) pos++;
        if(pos-first<=16) out[name]=Number(line.subarray(first,pos).toString('ascii'));
      } else if (line[pos]===123 && ((['root','payload'].includes(level) && name==='rate_limits') ||
          (level==='rate_limits' && (name==='primary'||name==='secondary')))) {
        out[name]=object(name);
      } else if ((name in fields || (name==='ordinal' && level==='root')) && line[pos]>=48 && line[pos]<=57) {
        let num=0;
        while (line[pos]>=48 && line[pos]<=57) num=10*num+line[pos++]-48;
        if (nonneg(num)) out[fields[name] || name]=num;
      } else if (line[pos]===123 && (
        (level==='root' && name==='payload') ||
        (['root','payload'].includes(level) && ['usage','token_usage','info'].includes(name)) ||
        (level!=='counts' && ['last_token_usage','total_token_usage'].includes(name)))) {
        out[name]=object(['payload','info','usage','token_usage'].includes(name)?name:'counts');
        if (!out[name]) return null;
      } else skip();
      ws();
      if (line[pos]===125) break;
      expect(44);
    }
    expect(125);
    return out;
  }
  try {
    const root=object('root');
    if (!root || !Number.isFinite(root.at)) return;
    const tagged=x=>x?.type==='token_count' || x?.type==='token_usage_record';
    const p=tagged(root) ? (root.payload || root) : root.type==='event_msg' && tagged(root.payload) ? root.payload : null;
    if (!p) return;
    const info=p.info || p.usage || p.token_usage || p;
    const cumulative=counts(info.total_token_usage);
    const last=counts(info.last_token_usage) || counts(info);
    const limits={},rate=p.rate_limits;
    if (rate?.codex===true) for(const b of [rate.primary,rate.secondary]){
      const k=b?.window_minutes===300?'five':b?.window_minutes===10080?'week':null;
      if(!k || !Number.isFinite(b.used_percent) || b.used_percent<0 || b.used_percent>100)continue;
      const reset=nonneg(b.resets_at)&&b.resets_at<4e10?b.resets_at*1000:null;
      limits[k]={pct:Math.round((100-b.used_percent)*100)/100,reset,at:root.at};
    }
    const model=info.last_token_usage?.model||info.model||p.model||root.model||info.total_token_usage?.model;
    if (cumulative || last || limits.five || limits.week) return {at:root.at,ordinal:root.ordinal,cumulative,last,limits,model};
  } catch { /* 文件可能正在写入，忽略不完整的末行 */ }
}
function counts(raw) {
  if (!raw || !keys.some(k=>nonneg(raw[k]))) return;
  const item = zero();
  for (const k of keys) if (nonneg(raw[k])) item[k]=raw[k];
  if (raw.total===undefined) item.total=item.input+item.output;
  return item;
}

function counter() {
  const limits={};
  const daily = new Map(), modelDays=new Map(), seen = new Set();
  let credited=zero(), previous, first;
  function accept(m) {
    if (!m) return;
    const {at,ordinal,cumulative,last}=m;
    for(const k of ['five','week'])if(m.limits?.[k] && (!limits[k] || limits[k].at<at))limits[k]=m.limits[k];
    if(!cumulative && !last)return;
    const mark=[ordinal??'',at,...keys.map(k=>(cumulative||last)[k])].join(':');
    if (seen.has(mark)) return;
    seen.add(mark);
    let delta=zero();
    if (cumulative) {
      if (previous && keys.every(k=>previous[k]===cumulative[k])) return;
      // 回退时开始新的累计段。仅有单轮值时先入账，下次累计值扣除已记部分。
      if (previous && cumulative.total<previous.total) credited=zero();
      for (const k of keys) delta[k]=Math.max(0,cumulative[k]-credited[k]);
      previous=cumulative;
      add(credited,delta);
    } else {
      delta=last;
      add(credited,delta);
    }
    if (!keys.some(k=>delta[k])) return;
    if (!first) first=at;
    const d=day(at);
    if (!daily.has(d)) daily.set(d,{date:d,...zero()});
    add(daily.get(d),delta);
    // 与日账共用已去重的增量。首条累计可能包含数轮，无法归属的部分单列。
    function book(model,amount){
      const k=d+'|'+model;
      if(!modelDays.has(k))modelDays.set(k,{date:d,model,...zero()});
      add(modelDays.get(k),amount);
    }
    if(!cumulative)book(m.model||'unattributed',delta);
    else if(m.model && last && last.total>0 && keys.every(k=>last[k]<=delta[k])){
      book(m.model,last);
      const rest=zero();
      for(const k of keys)rest[k]=delta[k]-last[k];
      if(keys.some(k=>rest[k]))book('unattributed',rest);
    }else book('unattributed',delta);
  }
  return {accept, result:()=>({first,days:[...daily.values()],limits,modelDays:[...modelDays.values()]})};
}

async function readSession(file) {
  const c=counter();
  let carry=Buffer.alloc(0), discarding=false;
  const limit=256*1024;
  for await (const chunk of fs.createReadStream(file,{highWaterMark:128*1024})) {
    let start=0;
    while (start<chunk.length) {
      const nl=chunk.indexOf(10,start);
      const piece=chunk.subarray(start,nl===-1?chunk.length:nl);
      if (!discarding) {
        if (carry.length+piece.length>limit) discarding=true;
        else {
          const line=carry.length ? Buffer.concat([carry,piece]) : piece;
          if (nl===-1) {
            const prefix=line.subarray(0,512);
            if (prefix.length===512 && !prefix.includes(event) && !prefix.includes(record)) discarding=true;
            else carry=line;
          } else c.accept(meter(line));
        }
      }
      if (nl===-1) break;
      start=nl+1; carry=Buffer.alloc(0); discarding=false;
    }
  }
  if (carry.length && !discarding) c.accept(meter(carry));
  const id=createHash('sha256').update(path.basename(file)).digest('hex').slice(0,8).toUpperCase();
  const {modelDays,...session}=c.result();
  return Object.defineProperty({id,...session},'modelDays',{value:modelDays});
}
function codexSource(root=roots.codex) {
  const index=indexed(readSession);
  return async function () {
    await checkPath(root,true);
    const files=[];
    for (const y of await filesIn(root,/^\d{4}$/,true))
      for (const m of await filesIn(y,/^(0[1-9]|1[012])$/,true))
        for (const d of await filesIn(m,/^(0[1-9]|[12]\d|3[01])$/,true))
          files.push(...await filesIn(d,/\.jsonl$/i));
    const {items,hit,skipped}=await index(files);
    const sessions=items.filter(s=>s.days.length).sort((a,b)=>b.first-a.first);
    const byDay=new Map();
    for (const s of sessions) for (const d of s.days) {
      if (!byDay.has(d.date)) byDay.set(d.date,{date:d.date,...zero()});
      add(byDay.get(d.date),d);
    }
    const limits={};
    for(const v of items)for(const k of ['five','week']){
      const b=v.limits[k];
      if(b && (!limits[k] || limits[k].at<b.at))limits[k]=b;
    }
    const result={sessions,days:[...byDay.values()].sort((a,b)=>a.date.localeCompare(b.date)),limits,files:files.length,hit,skipped};
    return Object.defineProperty(result,'modelDays',{value:sessions.flatMap(s=>s.modelDays)});
  };
}
module.exports={codexSource,readSession,meter,counter};
