'use strict';
const fs=require('node:fs/promises');
const path=require('node:path');
const {execFile}=require('node:child_process');
const {promisify}=require('node:util');
const {roots,time,checkPath}=require('./common');
const buckets=['gemini5','geminiWeek','claude5','claudeWeek'];

function parseUsage(json,at) {
  const groups=json?.command?.data?.groups ?? json?.groups;
  if (!Array.isArray(groups)) throw Error();
  const row={at};
  for (const group of groups) {
    const name=String(group?.name).trim().toLowerCase();
    const key=name==='gemini models'?'gemini':name==='claude and gpt models'?'claude':null;
    if (!key || !Array.isArray(group.buckets)) continue;
    for (const b of group.buckets) {
      const period=b?.window==='5h' || /^five hour/i.test(b?.name)?'5':
        b?.window==='weekly' || /^weekly/i.test(b?.name)?'Week':null;
      const value=b?.remaining_fraction;
      if (!period || !Number.isFinite(value) || value<0 || value>1) continue;
      const reset=time(b.reset_time);
      row[key+period]={pct:Math.round(value*10000)/100,reset:Number.isFinite(reset)?reset:null};
    }
  }
  if (!buckets.some(k=>row[k])) throw Error();
  return row;
}

async function query() {
  await checkPath(roots.agy);
  const {stdout}=await promisify(execFile)(roots.agy,['usage','--json'],{
    timeout:7000,windowsHide:true,encoding:'utf8',maxBuffer:512*1024
  });
  return JSON.parse(stdout.replace(/^\uFEFF/,''));
}
function snapshots(folder=roots.data) {
  const file=path.join(folder,'agy-snapshots.jsonl');
  async function guard() {
    await checkPath(folder,true);
    try { await checkPath(file); } catch(e) { if(e.code!=='ENOENT') throw e; }
  }
  return {
    async read() {
      await guard();
      let raw='';
      try { raw=await fs.readFile(file,'utf8'); } catch(e) { if(e.code!=='ENOENT') throw e; }
      const rows=[];
      for (const line of raw.split('\n')) {
        if (!line) continue;
        try {
          const data=JSON.parse(line);
          const row={at:data.at};
          if (!Number.isSafeInteger(row.at) || row.at<0 || row.at>8640000000000000) continue;
          for (const k of buckets) {
            const pct=data[k]?.pct, reset=data[k]?.reset;
            if (Number.isFinite(pct) && pct>=0 && pct<=100)
              row[k]={pct,reset:Number.isSafeInteger(reset)&&Math.abs(reset)<8640000000000000 ?reset:null};
          }
          if (buckets.some(k=>row[k])) rows.push(row);
        } catch {}
      }
      return rows.sort((a,b)=>a.at-b.at);
    },
    async append(row) {
      await guard();
      await fs.appendFile(file,JSON.stringify(row)+'\n','utf8');
    }
  };
}
function agySource(fetchUsage=query,history=snapshots(),clock=Date.now) {
  return async function() {
    let current,failed=false,saveError=false,timeout=false,rows=[];
    try {current=parseUsage(await fetchUsage(),clock());} catch (e) {failed=true;timeout=!!e?.killed || e?.code==='ETIMEDOUT';}
    try {
      rows=await history.read();
      if (current && !rows.some(row=>Math.floor(row.at/60000)===Math.floor(current.at/60000))) {
        await history.append(current);
        rows.push(current);
      }
    } catch {saveError=true;}
    const partial=!!current && buckets.some(k=>!current[k]);
    return {current:current??rows.at(-1)??null,failed,saveError,timeout,partial,rows};
  };
}
module.exports={parseUsage,agySource,snapshots};
