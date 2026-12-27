'use strict';
const fs = require('node:fs/promises');
const {roots,checkPath,nonneg,filesIn,indexed,day,time}=require('./common');

function report(r,mtime) {
  if (!r || Array.isArray(r) || typeof r!=='object') throw Error();
  const m = r.metrics || {};
  const number = (...ns)=>ns.find(nonneg);
  const id = typeof r.task_id==='string' && /^[\w-]{1,120}$/.test(r.task_id) ? r.task_id : undefined;
  const match=id?.match(/^task_(\d{4})(\d\d)(\d\d)_(\d\d)(\d\d)(\d\d)_/);
  const created=match ? Date.UTC(+match[1],+match[2]-1,...match.slice(3).map(Number)) : NaN;
  const start=[time(r.submitted_at),time(r.created_at),created,time(r.started_at),time(r.completed_at),time(r.finished_at)].find(Number.isFinite);
  const date=day(start??mtime);
  const status = String(r.status||'').toLowerCase();
  const state=['completed','success','succeeded'].includes(status)?'success':
    ['failed','error','timeout','timed_out','rejected'].includes(status)?'failure':
    ['cancelled','canceled','cancel','aborted'].includes(status)?'cancel':'other';
  const model=String(r.web_model || r.model || '');
  return {id,mtime,date,estimated:start===undefined,state,
    model:/^helium\b/i.test(model)?'helium':/^neon\b/i.test(model)?'neon':'unknown',
    duration:number(r.duration_ms,m.total_ms),tools:number(r.mcp_tool_calls,m.mcp_tool_calls),
    sent:number(m.mcp_request_bytes,r.mcp_request_bytes),received:number(m.mcp_response_bytes,r.mcp_response_bytes),
    retries:number(m.rate_limit_retries,r.rate_limit_retries)};
}
function empty(date) {
  return {date,count:0,success:0,failure:0,cancel:0,other:0,helium:0,neon:0,unknown:0,
    duration:0,durations:0,tools:0,sent:0,received:0,retries:0,recycle:0,park:0,coverage:0,estimated:0};
}
function summarize(reports,events) {
  const days=new Map(),unique=new Map();
  function get(d) { if(!days.has(d)) days.set(d,empty(d)); return days.get(d); }
  for(const r of reports) {
    const key=r.id??Symbol();
    if (!unique.has(key) || unique.get(key).mtime<r.mtime) unique.set(key,r);
  }
  for(const r of unique.values()) {
    const row=get(r.date);
    row.count++; row[r.state]++; row[r.model]++;
    if (r.estimated) row.estimated++;
    if (nonneg(r.duration)) row.durations++;
    if (nonneg(r.sent) && nonneg(r.received)) row.coverage++;
    for (const k of ['duration','tools','sent','received','retries']) row[k]+=r[k]??0;
  }
  for (const event of events) {
    const at=time(event?.at??event?.timestamp);
    if (!Number.isFinite(at)) continue;
    if (event.action==='auto_recycle') get(day(at)).recycle++;
    if (event.action==='auto_park') get(day(at)).park++;
  }
  return [...days.values()].sort((a,b)=>a.date.localeCompare(b.date));
}
function workerSource(dir=roots.reports,log=roots.events) {
  const read=indexed(async(file,mtime)=>report(JSON.parse((await fs.readFile(file,'utf8')).replace(/^\uFEFF/,'')),mtime));
  return async function() {
    if (!dir && !log) return {days:[],reportsOK:false,eventsOK:false,hit:0,skipped:0};
    let batch={items:[],hit:0,skipped:0}, reportsOK=false,eventsOK=false;
    const events=[];
    if (dir) {
      try {
        await checkPath(dir,true);
        batch=await read(await filesIn(dir,/\.json$/i));
        reportsOK=true;
      } catch {}
    }
    if (log) {
      try {
        await checkPath(log);
        for(const l of (await fs.readFile(log,'utf8')).split('\n')) {
          if (!l.trim()) continue;
          try {
            const e=JSON.parse(l.trim());
            if (e?.action==='auto_recycle' || e?.action==='auto_park') events.push({at:e.at??e.timestamp,action:e.action});
          } catch {batch.skipped++;}
        }
        eventsOK=true;
      } catch {}
    }
    if (!reportsOK && !eventsOK) throw Error();
    return {days:summarize(batch.items,events),reportsOK,eventsOK,hit:batch.hit,skipped:batch.skipped};
  };
}
module.exports={report,workerSource,summarize};
