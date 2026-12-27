'use strict';
const fs=require('node:fs/promises');
const path=require('node:path');
const {checkPath,roots}=require('./common');
const roles=['main','small'];
const file=role=>path.join(roots.data,'gemini-'+role+'.json');
function validate(raw,now=Date.now()){
  if(!raw||!Number.isSafeInteger(raw.at)||raw.at>now+60000||raw.at<1609459200000)return null;
  const out={at:raw.at};
  for(const k of ['five','week']){
    const a=raw[k];
    if(!a || !Number.isFinite(a.pct)||a.pct<0||a.pct>100)return null;
    if(a.reset!=null && (!Number.isSafeInteger(a.reset)||a.reset<raw.at-60000||a.reset>raw.at+(k==='five'?25:192)*3600000))return null;
    out[k]={pct:a.pct,reset:a.reset??null,at:raw.at};
  }
  return out;
}
async function read(role){
  if(!roles.includes(role))return null;
  const f=file(role);
  try{
    await checkPath(f);
    if((await fs.stat(f)).size>768)return null;
    return validate(JSON.parse(await fs.readFile(f,'utf8')));
  }catch{return null;}
}
async function save(role,obj){
  if(!roles.includes(role))throw Error();
  const record=validate(obj);
  if(!record||Date.now()-record.at>180000)throw Error();
  const f=file(role);
  await checkPath(roots.data,true);
  try{await checkPath(f);}catch(e){if(e.code!=='ENOENT')throw e;}
  const old=await read(role);
  if(!old || record.at>=old.at)await fs.writeFile(f,JSON.stringify(record),'utf8');
}
async function sync(req,res){
  const role=req.url.split('/').pop();
  function end(code,body=''){res.writeHead(code,{'Content-Type':'text/plain'});res.end(body);}
  if(!roles.includes(role)||!/^chrome-extension:\/\/[a-p]{32}$/.test(req.headers.origin||'')||
    req.headers['x-ledger']!=='gemini-usage-v1'||req.method!=='POST')return end(403);
  if(req.headers['transfer-encoding']||Number(req.headers['content-length']||0)>512)return end(400);
  if(!Number(req.headers['content-length']||0)){
    const latest=await read(role);
    return end(200,!latest||Date.now()-latest.at>=14*60000?'refresh':'fresh');
  }
  try{
    let raw='';
    for await(const b of req){raw+=b;if(raw.length>512)throw Error();}
    await save(role,JSON.parse(raw));
    end(200,'saved');
  }catch{end(400);}
}
module.exports={validate,read,save,sync};
