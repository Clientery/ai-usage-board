'use strict';
const {test}=require('node:test');
const assert=require('node:assert/strict');
const {decode,stamp,dedup}=require('../lib/antigravity');
const {ranges,mergeAgy}=require('../lib/extras');
const {validate}=require('../lib/web-usage');
const {percentRow,dateFor}=require('../gemini-main/meter');
function v(n){const a=[];do{const b=n%128;n=Math.floor(n/128);a.push(b+(n?128:0));}while(n);return Buffer.from(a);}
function f(k,n){if(typeof n==='number')return Buffer.concat([v(k*8),v(n)]);
 const b=Buffer.isBuffer(n)?n:Buffer.from(n);return Buffer.concat([v(k*8+2),v(b.length),b]);}
const group=(k,...args)=>f(k,Buffer.concat(args));
const privateText='PRIVATE_TEST_NEVER_DISPLAY';
function make(output=33,name='gemini-4-neon'){
 return group(1,f(1,privateText),f(2,privateText),
   group(4,f(1,1532),f(2,100),f(3,output),f(5,900),f(9,13),f(10,20)),
   f(19,name),group(20,f(1,'last_step_index'),f(2,'23')),group(20,f(1,'request_id'),f(2,privateText)));
}
test('反重力只解计量、模型白名单和步骤序号，输入含命中，输出已含思考',()=>{
 const r=decode(make());
 assert.deepEqual([r.model,r.input,r.cached,r.output,r.thinking,r.total,r.index],['gemini-4-neon',1000,900,33,13,1033,23]);
 assert.ok(!JSON.stringify(r).includes(privateText));
 assert.equal(decode(make(33,privateText)).model,'other');
 assert.equal(stamp(group(1,f(1,1798344338))),1798344338000);
});
test('反重力按真实数据库的字节类型识别模型，换代不需要改历史名称',()=>{
 for(const id of ['gemini-4-neon','gemini-4-helium','gemini-99-future','claude-99-preview']){
   assert.equal(decode(new Uint8Array(make(33,id))).model,id);
 }
 for(const id of ['gemini-text with spaces','claude-https://example.invalid','gemini-'+privateText])
   assert.equal(decode(new Uint8Array(make(33,id))).model,'other');
});
test('跳过无计量和损坏的记录，不把模型编号当消耗',()=>{
 assert.equal(decode(make(34)),undefined);
 assert.equal(decode(group(1,group(4,f(1,1558)),group(20,f(1,'last_step_index'),f(2,'5')),group(20,f(1,'request_id'),f(2,'x')))),null);
 assert.throws(()=>decode(make().subarray(0,9)));
});
test('跨客户端请求去重，按日、按模型拆分，人工与自动同日不叠加',()=>{
 const row={...decode(make()),date:'2026-12-27'};
 const x=dedup([{rows:[row]},{rows:[row,{...row,key:'2',model:'claude'}]}]);
 assert.equal(x.calls,2);assert.equal(x.duplicate,1);
 const merged=mergeAgy([{channel:'agy',date:row.date,total:450},{channel:'small',date:row.date,input:10,output:2,total:12}],x.days);
 const r=ranges([],merged,Date.parse('2026-12-27T01:00:00Z'))[0];
 assert.equal(r.total,2078);assert.equal(r.models.length,2);assert.equal(r.rows[1].days,1);
 assert.equal(r.rows[1].cached,1800);assert.ok(!JSON.stringify(r).includes('key'));
});
test('网页的已用换算成余量，跨年和过午夜重置，空值不填满',()=>{
 const t=new Date(2026,11,27,12,20).getTime();
 assert.deepEqual(percentRow('当前用量\n已使用 5% 重置时间：12:55',t),{pct:95,reset:new Date(2026,11,27,12,55).getTime()});
 assert.deepEqual(percentRow('每周限额 重置时间：1月3日9:55 已使用 0%',t),{pct:100,reset:new Date(2027,0,3,9,55).getTime()});
 assert.equal(dateFor('重置时间：01:30',t),new Date(2026,11,28,1,30).getTime());
 assert.equal(percentRow('已使用 124%',t),null);
 assert.equal(percentRow('无权限',t),null);
});
test('网页同步只保留两组百分比和时间，拒绝不完整、越界、无效数据',()=>{
 const at=Date.now();const payload={at,five:{pct:95,reset:at+60000,body:privateText},week:{pct:0,reset:null},email:privateText};
 assert.equal(validate(payload).week.pct,0);
 assert.equal(validate({...payload,five:{pct:101}}),null);
 assert.equal(validate({...payload,week:null}),null);
 assert.ok(!JSON.stringify(validate(payload)).includes(privateText));
});
test('两个扩展只匹配使用限额页面，未授予读取 Cookie、历史记录和聊天页面权限',()=>{
 for(const role of ['main','small']){
   const manifest=require('../gemini-'+role+'/manifest.json');
   assert.deepEqual(manifest.permissions,['alarms','storage']);
   assert.ok(manifest.content_scripts[0].matches.every(url=>/^https:\/\/gemini\.google\.com\/(?:u\/0\/)?usage(?:\/|\?\*)?$/.test(url)));
 }
});
test('插件识别真实页面上的两行，跳过导航和无关项',()=>{
 const {readQuota}=require('../gemini-main/meter');
 const current={tagName:'LI',innerText:'当前用量\n已使用 5%\n重置时间：12:55'};
 const other={tagName:'LI',innerText:'每周限额\n重置时间：1月3日9:55\n已使用 0%'};
 const label={innerText:'当前用量',closest:k=>k==='ul'?{children:[current,other]}:k==='li'?current:null};
 const event=readQuota({querySelectorAll:()=>[label]},new Date(2026,11,27,12,21).getTime());
 assert.equal(event.five.pct,95);assert.equal(event.week.pct,100);
 assert.deepEqual(Object.keys(event),['at','five','week']);
});
test('只接受来自扩展、路径和标记正确的用量提交',async()=>{
 const {sync}=require('../lib/web-usage');
 for(const [url,origin,tag] of [['main','https://gemini.google.com','gemini-usage-v1'],['no','chrome-extension://'+'a'.repeat(32),'gemini-usage-v1'],['main','chrome-extension://'+'a'.repeat(32),'refresh']]){
   let code;await sync({method:'POST',url:'/api/gemini/'+url,headers:{origin,'x-ledger':tag}},{writeHead:n=>code=n,end(){}});
   assert.equal(code,403);
 }
});
test('插件后台在两个账号中使用不同的本机路径，只发送允许的读数，拒绝其他页面和非顶层消息',async()=>{
 const vm=require('node:vm'),fs=require('node:fs'),path=require('node:path');
 for(const role of ['main','small']){
  const dir=path.join(__dirname,'../gemini-'+role);
  const all=[],listener={addListener(){}};
  let receive;
  const chrome={action:{onClicked:listener,setBadgeText(){},setBadgeBackgroundColor(){}},tabs:{onActivated:listener,onRemoved:listener},
    runtime:{id:'a'.repeat(32),getManifest:()=>require(path.join(dir,'manifest.json')),onInstalled:listener,onStartup:listener,onMessage:{addListener:f=>receive=f}},
    alarms:{onAlarm:listener}};
  vm.runInNewContext(fs.readFileSync(path.join(dir,'worker.js'),'utf8'),{chrome,AbortSignal,fetch:async(url,args)=>{all.push({url,args});return {ok:true,text:async()=>'saved'};}});
  const sender={url:'https://gemini.google.com/usage',tab:{id:3},id:chrome.runtime.id,frameId:0};
  const data={at:Date.now(),five:{pct:91,reset:null},week:{pct:77,reset:null},title:privateText};
  receive({data},{...sender,frameId:2},()=>{});
  receive({data},{...sender,url:'https://gemini.google.com/app'},()=>{});
  assert.equal(all.length,0);
  await new Promise(done=>receive({data},sender,done));
  assert.equal(all[0].url,'http://127.0.0.1:31867/api/gemini/'+role);
  assert.equal(all[0].args.credentials,'omit');assert.ok(!all[0].args.body.includes(privateText));
 }
});
function createWorkerEnv(opts={}){
 const vm=require('node:vm'),fs=require('node:fs'),path=require('node:path');
 const role=opts.role||'main';
 const dir=path.join(__dirname,'../gemini-'+role);
 const store=opts.store||{};
 const events={created:[],removed:[],alarms:[],fetches:[],onMessage:null,onAlarm:null,onActivated:null,onRemoved:null,onInstalled:null,onStartup:null};
 const chrome={
  action:{onClicked:{addListener(){}},setBadgeText(){},setBadgeBackgroundColor(){}},
  windows:{getAll:async()=>opts.windows||[]},
  tabs:{
   create:async params=>{events.created.push(params);return {id:opts.newTabId||99};},
   get:async id=>(opts.tabs&&opts.tabs[id])||null,
   remove:async id=>{events.removed.push(id);},
   onActivated:{addListener:f=>events.onActivated=f},
   onRemoved:{addListener:f=>events.onRemoved=f}
  },
  storage:{session:{
   get:async k=>({[k]:store[k]}),
   set:async o=>Object.assign(store,o),
   remove:async k=>{delete store[k];}
  }},
  runtime:{
   id:'a'.repeat(32),
   getManifest:()=>require(path.join(dir,'manifest.json')),
   onInstalled:{addListener:f=>events.onInstalled=f},
   onStartup:{addListener:f=>events.onStartup=f},
   onMessage:{addListener:f=>events.onMessage=f}
  },
  alarms:{
   create:(name,info)=>{events.alarms.push({name,info});},
   onAlarm:{addListener:f=>events.onAlarm=f}
  }
 };
 vm.runInNewContext(fs.readFileSync(path.join(dir,'worker.js'),'utf8'),{
  chrome,AbortSignal,Date,
  fetch:async(url,args)=>{events.fetches.push({url,args});return {ok:true,text:async()=>opts.reply||'refresh'};}
 });
 return {chrome,store,events};
}
const flush=()=>new Promise(r=>setImmediate(r));
test('无未最小化普通窗口时，定时自动同步不创建新标签也不抢焦点',async()=>{
 const {events}=createWorkerEnv({windows:[{id:1,type:'normal',state:'minimized',focused:false},{id:2,type:'popup',state:'normal',focused:false}]});
 events.onAlarm({name:'quota'});
 await flush();await flush();
 assert.equal(events.created.length,0);
});
test('存在多个普通窗口时，定时同步优先选择非焦点未最小化普通窗口且保持后台',async()=>{
 const {events}=createWorkerEnv({windows:[
  {id:10,type:'normal',state:'minimized',focused:false},
  {id:20,type:'normal',state:'normal',focused:true},
  {id:30,type:'normal',state:'normal',focused:false}
 ]});
 events.onAlarm({name:'quota'});
 await flush();await flush();
 assert.deepEqual(JSON.parse(JSON.stringify(events.created)),[{windowId:30,url:'https://gemini.google.com/usage',active:false}]);
 assert.ok(events.alarms.some(a=>a.name==='quota_cleanup'));
});
test('跳转带查询参数网址且模拟重启恢复会话存储后，读数和超时闹钟均可关闭后台标签',async()=>{
 const redirected='https://gemini.google.com/u/0/usage?hl=zh-CN';
 const tab={id:77,active:false,url:redirected};
 const env1=createWorkerEnv({store:{createdTab:{id:77,at:Date.now()}},tabs:{77:tab},reply:'saved'});
 const sender={url:redirected,tab:{id:77},id:'a'.repeat(32),frameId:0};
 const data={at:Date.now(),five:{pct:80,reset:null},week:{pct:60,reset:null}};
 await new Promise(done=>env1.events.onMessage({data},sender,done));
 await flush();
 assert.deepEqual(env1.events.removed,[77]);

 const env2=createWorkerEnv({store:{createdTab:{id:77,at:Date.now()}},tabs:{77:tab}});
 env2.events.onAlarm({name:'quota_cleanup'});
 await flush();await flush();
 assert.deepEqual(env2.events.removed,[77]);
});
test('用户激活自建标签后，后续超时闹钟和读数均不会误关该标签',async()=>{
 const tab={id:88,active:false,url:'https://gemini.google.com/usage'};
 const {events,store}=createWorkerEnv({store:{createdTab:{id:88,at:Date.now()}},tabs:{88:tab},reply:'saved'});
 events.onActivated({tabId:88});
 await flush();
 assert.equal(store.createdTab,undefined);
 events.onAlarm({name:'quota_cleanup'});
 await flush();
 const sender={url:tab.url,tab:{id:88},id:'a'.repeat(32),frameId:0};
 const data={at:Date.now(),five:{pct:80,reset:null},week:{pct:60,reset:null}};
 await new Promise(done=>events.onMessage({data},sender,done));
 await flush();
 assert.equal(events.removed.length,0);
});
test('onStartup 与 onInstalled 仅注册 quota 定时闹钟，不立即打开标签',async()=>{
 const {events}=createWorkerEnv({windows:[{id:1,type:'normal',state:'normal',focused:true}]});
 events.onInstalled();
 events.onStartup();
 await flush();
 assert.equal(events.created.length,0);
 assert.deepEqual(JSON.parse(JSON.stringify(events.alarms)),[
  {name:'quota',info:{periodInMinutes:5}},
  {name:'quota',info:{periodInMinutes:5}}
 ]);
});
