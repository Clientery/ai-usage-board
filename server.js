'use strict';
const http = require('node:http');
const path = require('node:path');
const fs = require('node:fs');
const {spawn} = require('node:child_process');
const {roots} = require('./lib/common');
const {codexSource} = require('./lib/codex');
const {workerSource} = require('./lib/worker');
const {agySource} = require('./lib/agy');
const {forPanel} = require('./lib/panel');
const {panelExtra}=require('./lib/extras');
const {notice}=require('./lib/notices');
const webUsage=require('./lib/web-usage');
const host = '127.0.0.1', port = 31867;
const address=host+':'+port, origin='http://'+address;

async function collect(name,source) {
  const start=performance.now();
  let value=null, state='ok';
  try {
    value=await source();
    if (value.failed) state='error';
    else if (value.saveError || value.skipped || value.partial || value.eventsOK===false || value.reportsOK===false) state='partial';
  } catch { state='error'; }
  return {name,state,ms:Math.round(performance.now()-start),at:Date.now(),value};
}
function createService(sources={agy:agySource(),codex:codexSource(),worker:workerSource()},extras=panelExtra,announcement=notice) {
  const resources=new Map([
    ['/', ['index.html','text/html']],['/app.js',['app.js','text/javascript']],
    ['/style.css',['style.css','text/css']],['/mark.svg',['mark.svg','image/svg+xml']]
  ]);
  const pages=new Map([...resources].map(([url,[file,type]])=>[url,{type,body:fs.readFileSync(path.join(__dirname,'public',file))}]));
  const pending=new Map();
  let lastNotice=0, notices;
  function refresh(quick) {
    return Object.entries(sources).filter(([key])=>!quick || key!=='agy').map(([key,get])=>{
      if (!pending.has(key)) pending.set(key,collect(key,get).finally(()=>pending.delete(key)));
      return pending.get(key);
    });
  }
  return http.createServer(async (req,res)=>{
    res.setHeader('Cache-Control','no-store');
    res.setHeader('Content-Security-Policy',"default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'");
    res.setHeader('Cross-Origin-Resource-Policy','same-origin');
    res.setHeader('Referrer-Policy','no-referrer');
    res.setHeader('X-Content-Type-Options','nosniff');
    function deny(code) {res.writeHead(code);res.end();}
    if (req.headers.host!==address) return deny(403);
    if (/^\/api\/gemini\/(main|small)$/.test(req.url))return webUsage.sync(req,res).catch(()=>deny(400));
    if (req.headers.origin && req.headers.origin!==origin) return deny(403);
    if (req.method==='GET' && req.url==='/api/ready') return res.end('ai-ledger-panel-1');
    if (req.method==='GET' && pages.has(req.url)) {
      const p=pages.get(req.url);
      res.writeHead(200,{'Content-Type':p.type+'; charset=utf-8'});
      return res.end(p.body);
    }
    if(req.method==='POST' && req.url==='/api/notice'){
      if(req.headers['x-ledger']!=='check-public' || req.headers['transfer-encoding'] || Number(req.headers['content-length']||0)!==0)return deny(403);
      if(!notices || Date.now()-lastNotice>=60000){
        lastNotice=Date.now();
        notices=announcement().catch(()=>null);
      }
      const data=await notices;
      res.writeHead(data?200:503,{'Content-Type':'application/json; charset=utf-8'});
      return res.end(JSON.stringify(data));
    }
    const panel=req.url==='/api/panel' || req.url==='/api/panel/quick';
    if ((req.url==='/api/refresh' || panel) && req.method==='POST') {
      if (req.headers['x-ledger']!=='refresh' || req.headers['transfer-encoding'] || Number(req.headers['content-length']||0)!==0) return deny(403);
      res.writeHead(200,{'Content-Type':'application/x-ndjson; charset=utf-8'});
      res.flushHeaders();
      const tasks=refresh(req.url==='/api/panel/quick');
      await Promise.all(tasks.map(p=>p.then(async packet=>{
        const out=panel?forPanel(packet):packet;
        if(panel && packet.name==='codex'){
          try{Object.assign(out,await extras(packet));}catch{out.state='partial';}
        }
        if (!res.destroyed) res.write(JSON.stringify(out)+'\n');
      })));
      return res.end();
    }
    deny(404);
  });
}
if (require.main===module) {
  fs.mkdirSync(roots.data,{recursive:true});
  const server=createService();
  const panelMode=process.argv.includes('--panel');
  function openPage() {
    spawn('cmd.exe',['/d','/c','start','',origin+'/'],{windowsHide:true,stdio:'ignore'})
      .on('error',()=>console.log('请在浏览器打开上方地址。'));
  }
  server.on('error',e=>{
    if (panelMode) return process.exit(1);
    if (e.code==='EADDRINUSE' && process.argv.includes('--open')) {
      fetch(origin+'/api/ready',{redirect:'error',signal:AbortSignal.timeout(1500)})
        .then(r=>r.text()).then(t=>{if (t!=='ai-ledger-panel-1') throw Error();openPage();})
        .catch(()=>{console.error('端口已被其他程序使用。');process.exitCode=1;});
      return;
    }
    console.error(e.code==='EADDRINUSE'?'端口已被占用。若看板已打开，请使用原窗口。':'本机服务未能启动。');
    process.exitCode=1;
  });
  server.listen(port,host,()=>{
    console.log('AI 总账监控看板已启动   '+origin+'\n关闭本窗口或按 Ctrl+C 即停止服务。');
    if (process.argv.includes('--open')) openPage();
    if (panelMode) {
      // 仅副屏启动的子进程跟随窗口的匿名管道退出。普通看板仍由命令行管理。
      process.stdin.once('end',()=>process.exit(0));
      process.stdin.once('error',()=>process.exit(0));
      process.stdin.resume();
    }
  });
}
module.exports={collect,createService,origin};
