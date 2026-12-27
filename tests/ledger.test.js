'use strict';
const {test}=require('node:test');
const assert=require('node:assert/strict');
const {counter,meter,readSession}=require('../lib/codex');
const {report,summarize}=require('../lib/worker');
const {agySource,parseUsage}=require('../lib/agy');
const {collect,createService,origin}=require('../server');
const {forPanel}=require('../lib/panel');
const {parseMeters,flowMeter,ranges}=require('../lib/extras');
const {digest}=require('../lib/notices');
const {day,indexed}=require('../lib/common');
const start=Date.parse('2026-01-01T15:59:59Z');
const iso=i=>new Date(start+i*1000).toISOString();
const forbidden='合成样本_不应外传_123';
const encode=o=>Buffer.from(JSON.stringify(o));
test('Codex 限额事件独立于 Token，精确识别 5 小时、每周和秒级重置时间，过滤其他模型池',()=>{
  const rate={limit_id:'codex',primary:{used_percent:32.5,window_minutes:300,resets_at:1800000000},
    secondary:{used_percent:10,window_minutes:10080,resets_at:1800300000},credits:forbidden};
  const get=()=>meter(encode({timestamp:iso(0),type:'event_msg',payload:{type:'token_count',info:null,rate_limits:rate}}));
  const m=get();
  assert.equal(m.limits.five.pct,67.5);
  assert.equal(m.limits.week.pct,90);
  assert.equal(m.limits.week.reset,1800300000000);
  assert.equal(run(m).length,0);
  assert.ok(!JSON.stringify(m).includes(forbidden));
  rate.limit_id='another';
  assert.equal(get(),undefined);
});
test('Flow 只接受 account 中的三个字段，不把生成任务估算、空值和正文当成积分',()=>{
  const x=flowMeter(encode({credits:9,account:{other:forbidden,notes:[{credits:999}],credits:0,
    creditsResetAt:iso(2),lastSyncedAt:iso(1)},jobs:[{credits:400}]}));
  assert.deepEqual(x,{credits:0,reset:start+2000,at:start+1000});
  assert.equal(flowMeter(encode({account:{credits:null}})),null);
  assert.equal(flowMeter(encode({account:{credits:-1}})),null);
});
test('多渠道范围保持独立、同日累计覆盖、缺项不补零，不能用额度补 Token',()=>{
  const m=parseMeters([{channel:'main',date:'2026-01-01',input:17,output:3},
   {channel:'main',date:'2026-01-01',input:30,output:5,cached:12},
   {channel:'small',at:iso(0),pct:72,nanoRemaining:7},{channel:'agy',date:'2025-12-25',input:71,output:6},
   {channel:'codex',date:'2026-01-01',input:8800,output:1}].map(v=>JSON.stringify(v)).join('\n'));
  const rows=ranges([{date:'2026-01-01',...usageForDay()}],m.days,start);
  function usageForDay(){return {input:10,output:3,cached:2,total:13};}
  assert.equal(rows[0].total,48);assert.equal(rows[0].reported,2);
  assert.equal(rows[0].rows[2].cached,12);assert.equal(rows[0].rows[3],null);
  assert.equal(rows[1].total,48);assert.equal(rows[2].total,125);
  assert.equal(rows[3].rows[1].cached,null);
  assert.equal(m.quotas.nano,undefined);assert.equal(m.quotas.small.pct,72);
});
test('Tibo 公告只收指定作者和原帖，区分截止时间、套餐和已完成事件，去重后计数',()=>{
  const nextScheduled={kind:'reset_scheduled',resetType:'global',scheduleState:'pending',author:{handle:'thsottiaux'},
    source:{origin:'x',url:'https://x.com/thsottiaux/status/1234567891234567890'},effectiveAt:iso(2000),
    scheduleConstraint:'deadline',scope:{plans:['plus']},scheduleWindow:{endAt:iso(3600)}};
  const e={kind:'reset_completed',resetType:'global',completedAt:iso(-10),signalId:'a'};
  const r=digest({nextScheduled,latestGlobal:e},[e,e,{...e,signalId:'b',resetType:'banked'},
    {...e,signalId:'c',completedAt:iso(-40*86400)}],start);
  assert.equal(r.count,1);assert.equal(r.next.plan,'Plus');assert.equal(r.next.limit,true);
  assert.equal(r.next.at,start+3600000);assert.equal(r.latest,start-10000);
  assert.equal(digest({nextScheduled},null,start+3700000).next,null);
  nextScheduled.author.handle='unverified';
  assert.equal(digest({nextScheduled},[],start).next,null);
  nextScheduled.author.handle='thsottiaux';nextScheduled.source.url='https://example.invalid';
  assert.equal(digest({nextScheduled},[],start).next,null);
});
test('普通刷新不联网查公告，专用查询须校验请求标记并在一分钟内复用',async()=>{
  let calls=0;
  const server=createService({},async()=>({}),async()=>{calls++;return {count:3};});
  async function call(url,tag){
    let code;await server.listeners('request')[0]({url,method:'POST',headers:{host:new URL(origin).host,'x-ledger':tag}},
      {setHeader(){},writeHead(c){code=c;},flushHeaders(){},write(){},end(){}});
    return code;
  }
  assert.equal(await call('/api/panel','refresh'),200);
  assert.equal(await call('/api/notice','refresh'),403);
  assert.equal(calls,0);
  assert.equal(await call('/api/notice','check-public'),200);
  assert.equal(await call('/api/notice','check-public'),200);
  assert.equal(calls,1);
});
test('副屏仅传北京时间当天的合计和当前余额，过滤会话编号、历史和额外字段',()=>{
  const p={name:'codex',at:start,ms:10,state:'ok',value:{sessions:[{id:forbidden}],days:[
    {date:'2026-01-01',total:91,other:forbidden},{date:'2026-01-02',total:12}]}};
  const c=forPanel(p);
  assert.equal(c.total,91);assert.equal(c.available,true);
  assert.ok(!JSON.stringify(c).includes(forbidden));
  const a=forPanel({...p,name:'agy',value:{current:{at:start},rows:[forbidden],failed:true}});
  assert.equal(a.stale,true);assert.ok(!JSON.stringify(a).includes(forbidden));
  assert.equal(forPanel({...p,value:null}).available,false);
});
test('每分钟更新本地统计时不会调用 agy，完整刷新允许余额采集，网页和副屏复用同一在途任务',async()=>{
  let queries=0,scans=0;
  const s=createService({agy:async()=>{queries++;return {current:{at:start}};},
    codex:async()=>{scans++;return {days:[]};},worker:async()=>({days:[],reportsOK:true})},async()=>({}));
  async function req(url){
    const lines=[];
    await s.listeners('request')[0]({url,method:'POST',headers:{host:new URL(origin).host,'x-ledger':'refresh'}},
      {setHeader(){},writeHead(){},flushHeaders(){},write(line){lines.push(JSON.parse(line));},end(){}});
    return lines;
  }
  assert.equal((await req('/api/panel/quick')).length,2);
  assert.equal(queries,0);assert.equal(scans,1);
  const [panel,all]=await Promise.all([req('/api/panel'),req('/api/refresh')]);
  assert.equal(panel.length,3);assert.equal(all.length,3);
  assert.equal(queries,1);assert.equal(scans,2);
});
test('页面标识唯一，避免图标和动态时钟相互覆盖',()=>{
  const html=require('node:fs').readFileSync(require('node:path').join(__dirname,'../public/index.html'),'utf8');
  const ids=Array.from(html.matchAll(/\bid="([^"]+)"/g),m=>m[1]);
  assert.equal(new Set(ids).size,ids.length);
  assert.match(html,/<span id="clock">/);
});
function usage(x) {
  return {input_tokens:10*x,cached_input_tokens:6*x,output_tokens:3*x,reasoning_output_tokens:x,total_tokens:13*x};
}
function row(i,total,last) {
  return meter(encode({timestamp:iso(i),ordinal:i,type:'event_msg',payload:{type:'token_count',
    info:{total_token_usage:total&&usage(total),last_token_usage:last&&usage(last)}}}));
}
function run(...records) {
  const c=counter();
  records.forEach(m=>c.accept(m));
  return c.result().days;
}
test('Astra 和自动审核仅按对应增量入账，累计不重算，未标模型不算到 Astra',()=>{
  const c=counter();
  function measured(i,model,n){
    return meter(encode({timestamp:iso(i),ordinal:i,type:'token_usage_record',
      payload:{model,usage:usage(n),command:{model:'gpt-99-test'},text:forbidden}}));
  }
  [measured(0,'gpt-6.3-astra',2),row(1,2,2),measured(2,'codex-auto-review',1),row(3,3,1),
    measured(4,'gpt-99-future',4),row(5,7,4),row(6,8,1)].forEach(c.accept);
  const {days,modelDays}=c.result(),all=ranges(days,[],start+86400000,modelDays)[3];
  assert.equal(all.total,8*13);
  assert.deepEqual(all.codexModels.map(v=>[v.model,v.total]),[
    ['gpt-99-future',52],['gpt-6.3-astra',26],['codex-auto-review',13],['unattributed',13]]);
  for(const key of ['input','cached','output','thinking','total'])
    assert.equal(all.codexModels.reduce((x,m)=>x+m[key],0),all.rows[0][key]);
  assert.ok(!JSON.stringify(all).includes(forbidden));
  assert.equal(measured(1,'gpt-'+forbidden,5).model,undefined);
  const today=ranges(days,[],start+86400000,modelDays)[0];
  assert.ok(!today.codexModels.some(r=>r.model==='gpt-6.3-astra'));
  assert.ok(today.codexModels.some(r=>r.model==='gpt-99-future'));
});
test('累计首条带模型名时，仅把可校验的末轮分给对应模型',()=>{
  const c=counter();
  c.accept({...row(0,5,2),model:'gpt-6.3-astra'});
  assert.deepEqual(c.result().modelDays.map(m=>[m.model,m.total]),[['gpt-6.3-astra',26],['unattributed',39]]);
});
test('累计值和单轮同时存在时只算一次，重复的累计不再算，跨北京时间零点按增量入账',()=>{
  const rows=run(row(0,5,2),row(1,5,2),row(2,8,3),row(2,8,3));
  assert.deepEqual(rows,[
    {date:'2026-01-01',input:50,cached:30,output:15,thinking:5,total:65},
    {date:'2026-01-02',input:30,cached:18,output:9,thinking:3,total:39}]);
  assert.equal(rows[0].cached/rows[0].input,.6);
});
test('单轮计量过渡到累计值、累计重置和直接计量事件',()=>{
  const a=meter(encode({type:'token_usage_record',timestamp:iso(3),usage:usage(4)}));
  const rows=run(row(1,null,2),row(2,5,3),a,a,row(4,11,2),row(5,1,1));
  assert.equal(rows[0].total,12*13);
  assert.equal(rows[0].thinking,12);
});
test('正文、提示词、工具指令、伪装计量文本和无效字段不会进入任何计量结果',()=>{
  const fake={type:'token_count',info:{total_token_usage:usage(800)}};
  for (const type of ['user_message','agent_message','function_call','command_execution']) {
    assert.equal(meter(encode({type:'event_msg',timestamp:iso(0),payload:{type,text:forbidden,command:fake}})),undefined);
  }
  const x=meter(encode({timestamp:iso(0),type:'event_msg',payload:{
    type:'token_count',message:forbidden,command:{total_token_usage:usage(700)},
    info:{total_token_usage:{...usage(2),prompt:forbidden,extra:{input_tokens:5000}},text:[forbidden]}}}));
  assert.equal(x.cumulative.input,20);
  assert.doesNotMatch(JSON.stringify(x),new RegExp(forbidden+'|message|prompt|command'));
  assert.equal(meter(Buffer.from('{"type":"token_count","info":')),undefined);
  assert.equal(meter(encode({type:'token_count',timestamp:iso(1),info:null})),undefined);
});
test('相同文件复用索引，改写、增量和移出列表时失效，拒绝硬链接',async t=>{
  const stat={nlink:1n,ino:1n,mtimeNs:1n,mtimeMs:1n,size:50n,isFile:()=>true};
  t.mock.method(require('node:fs/promises'),'lstat',async()=>stat);
  let count=0;
  const fn=indexed(async()=>++count);
  const files=[__filename];
  assert.equal((await fn(files)).hit,0);
  assert.equal((await fn(files)).hit,1);
  stat.mtimeNs++;
  assert.equal((await fn(files)).hit,0);
  stat.size++;
  assert.equal((await fn(files)).hit,0);
  await fn([]);
  assert.equal((await fn(files)).hit,0);
  stat.nlink=2n;
  assert.equal((await fn(files)).skipped,1);
  assert.equal(count,4);
});
test('跨数据块的计量正确入账，超长正文、伪造字段和文件名不会进入汇总',async t=>{
  const msg=encode({timestamp:iso(0),type:'event_msg',payload:{type:'user_message',
    text:forbidden.repeat(24000),token_count:usage(400)}});
  const valid=encode({timestamp:iso(2),ordinal:42,type:'event_msg',payload:{type:'token_count',
    info:{total_token_usage:usage(4),last_token_usage:usage(4)},command:forbidden}});
  t.mock.method(require('node:fs'),'createReadStream',()=>require('node:stream').Readable.from([
    msg.subarray(0,10),msg.subarray(10,170000),msg.subarray(170000),Buffer.from('\r\n'),
    valid.subarray(0,17),valid.subarray(17,129),valid.subarray(129)
  ]));
  const data=await readSession(forbidden+'.jsonl');
  assert.equal(data.days.length,1);
  assert.equal(data.days[0].total,52);
  assert.ok(!JSON.stringify(data).includes(forbidden));
});
test('派单缺失字段、无效耗时、无模型与重复报告可容错，只投影计量字段',()=>{
  const r=report({summary:forbidden,command:forbidden,task_id:'x',duration_ms:-12},start);
  const s=summarize([r,r,report({},start)],[])[0];
  assert.equal(s.count,2);assert.equal(s.unknown,2);assert.equal(s.other,2);
  assert.equal(s.durations,0);assert.equal(s.coverage,0);
  assert.ok(!JSON.stringify([r,s]).includes(forbidden));
});
test('派单号为 UTC，按北京时间分日，统计模型、状态、工具、字节及恢复动作',()=>{
  const rs=['completed','failed','timed_out','cancelled','completed_unreported'].map((status,i)=>report({
    status,task_id:'task_20260101_160000_'+i,web_model:i===0?'Helium High':'Neon Medium',
    duration_ms:1000,mcp_tool_calls:2,metrics:{mcp_tool_calls:2,mcp_request_bytes:30,mcp_response_bytes:20,rate_limit_retries:1}},start));
  const rows=summarize(rs,['auto_park','auto_recycle','restored'].map(action=>({at:iso(2),action})));
  assert.equal(rows.length,1);
  const s=rows[0];
  assert.deepEqual([s.date,s.count,s.success,s.failure,s.cancel,s.other,s.helium,s.neon],['2026-01-02',5,1,2,1,1,1,4]);
  assert.deepEqual([s.tools,s.sent,s.received,s.retries,s.park,s.recycle,s.durations,s.duration],[10,150,100,5,1,1,5,5000]);
});
const fakeUsage={response:forbidden,command:{data:{groups:[
  {name:'Gemini Models',buckets:[{window:'weekly',remaining_fraction:.1234,reset_time:iso(2)},{window:'5h',remaining_fraction:0}]},
  {name:'Claude and GPT models',buckets:[{window:'weekly',remaining_fraction:1},{window:'5h',remaining_fraction:.86}]}]}}};
function history() {const list=[];return {list,read:async()=>list.slice(),append:async r=>list.push(r)};}
test('模型组、零余额、缺少重置时间、同分钟去重和下一分钟追加',async()=>{
  const h=history();let now=start;
  const get=agySource(async()=>fakeUsage,h,()=>now);
  const a=await get();await get();
  assert.equal(h.list.length,1);
  assert.equal(a.current.gemini5.pct,0);
  assert.equal(a.current.geminiWeek.pct,12.34);
  assert.equal(day(a.current.geminiWeek.reset),'2026-01-02');
  assert.deepEqual(a.current.claudeWeek,{pct:100,reset:null});
  assert.ok(!JSON.stringify(a).includes(forbidden));
  now+=60000;await get();assert.equal(h.list.length,2);
  assert.throws(()=>parseUsage({},now));
});
test('大号查询超时回退到上次快照且不追加，其他来源照常完成',async()=>{
  const h=history();
  const fail=agySource(async()=>{throw Object.assign(Error(forbidden),{killed:true});},h);
  assert.equal((await fail()).current,null);
  await agySource(async()=>fakeUsage,h,()=>start)();
  const [a,c]=await Promise.all([collect('agy',fail),collect('codex',async()=>({days:[]}))]);
  assert.equal(a.state,'error');assert.equal(a.value.timeout,true);
  assert.equal(a.value.current.at,start);assert.equal(h.list.length,1);
  assert.equal(c.state,'ok');assert.ok(!JSON.stringify(a).includes(forbidden));
});
test('快照写入失败时保留可用余额，不泄露内部异常',async()=>{
  const h=history();h.append=async()=>{throw Error(forbidden);};
  const a=await collect('agy',agySource(async()=>fakeUsage,h,()=>start));
  assert.equal(a.state,'partial');assert.equal(a.value.current.claude5.pct,86);
  assert.ok(!JSON.stringify(a).includes(forbidden));
});
test('网络接口固定回环地址，拒绝跨站、任意文件和无标记请求，异常不外泄',async()=>{
  const {EventEmitter}=require('node:events');
  const server=createService({codex:async()=>{throw Error(forbidden);}});
  async function request(url,method='POST',headers={}) {
    const res=new EventEmitter();let body='',code;
    Object.assign(res,{setHeader(){},writeHead(n){code=n;},flushHeaders(){},write(s){body+=s;},end(){}});
    await server.listeners('request')[0]({url,method,headers:{host:new URL(origin).host,'x-ledger':'refresh',...headers}},res);
    return {code,body};
  }
  assert.equal(new URL(origin).hostname,'127.0.0.1');
  assert.equal((await request('/api/refresh','POST',{origin:'https://example.invalid'})).code,403);
  assert.equal((await request('/api/refresh','POST',{host:'example.invalid'})).code,403);
  assert.equal((await request('/api/refresh','POST',{'x-ledger':null})).code,403);
  assert.equal((await request('/data/agy-snapshots.jsonl','GET')).code,404);
  assert.equal((await request('/../server.js','GET')).code,404);
  const r=await request('/api/refresh');
  assert.equal(r.code,200);assert.equal(JSON.parse(r.body).state,'error');
  assert.ok(!r.body.includes(forbidden));
});
