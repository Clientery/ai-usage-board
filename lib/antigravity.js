'use strict';
const fs=require('node:fs/promises');
const os=require('node:os');
const path=require('node:path');
const {pathToFileURL}=require('node:url');
const {createHash}=require('node:crypto');
const {DatabaseSync}=require('node:sqlite');
const {checkPath,filesIn,day}=require('./common');

const roots=['antigravity','antigravity-cli'].map(v=>path.join(os.homedir(),'.gemini',v,'conversations'));
const requests=Buffer.from('request_id'),stepIndex=Buffer.from('last_step_index');
const {modelId}=require('./model-id');
function integer(b,at,end){
  let value=0,shift=1;
  for(let n=0;n<10 && at<end;n++){
    const next=b[at++];
    value+=(next&127)*shift;
    if(next<128)return [value,at];
    shift*=128;
  }
  throw Error();
}
// 只读 protobuf 的标签和长度，未选中的负载直接跳过，不反序列化正文、提示词、工具参数。
function fields(b,visit){
  for(let p=0;p<b.length;){
    const [tag,pos]=integer(b,p,b.length),f=tag>>>3,w=tag&7;
    if(!f || tag>0xffffffff)throw Error();
    p=pos;
    if(w===0){
      const [v,next]=integer(b,p,b.length);p=next;
      visit(f,v,0,0);
    }else if(w===1)p+=8;
    else if(w===5)p+=4;
    else if(w===2){
      const [len,start]=integer(b,p,b.length);
      p=start+len;
      if(p>b.length)throw Error();
      visit(f,undefined,start,p);
    }else throw Error();
    if(p>b.length)throw Error();
  }
}
function stamp(bytes){
  if(!bytes || bytes[0]!==10 || bytes[2]!==8 || bytes[1]<4)return;
  const [secs]=integer(bytes,3,Math.min(2+bytes[1],bytes.length));
  if(secs>=1609459200 && secs<4102444800)return secs*1000;
}
function decode(row){
  let gen,usage,model='other',index,key;
  fields(row,(f,n,i,j)=>{if(f===1 && n===undefined)gen=row.subarray(i,j);});
  if(!gen)return;
  fields(gen,(f,n,i,j)=>{
    if(n!==undefined)return;
    if(f===4)usage=gen.subarray(i,j);
    if(f===19)model=modelId(gen.subarray(i,j))||'other';
    if(f!==20||j-i>512)return;
    const pair=gen.subarray(i,j);let name,value;
    fields(pair,(a,v,x,y)=>{if(v===undefined){if(a===1)name=pair.subarray(x,y);if(a===2)value=pair.subarray(x,y);}});
    if(!value || !name)return;
    if(requests.equals(name)&&value.length)key=createHash('sha256').update(value).digest('hex').slice(0,32);
    if(stepIndex.equals(name) && value.length>0 && value.length<=10 && value.every(c=>c>=48&&c<=57)){
      index=0;for(const b of value)index=index*10+b-48;
    }
  });
  if(!usage || !key || index===undefined)return;
  const v={};
  fields(usage,(f,n)=>{
    if(![2,3,5,9,10].includes(f)||n===undefined)return;
    if(!Number.isSafeInteger(n)||n>1e9)throw Error();
    v[f]=n;
  });
  // 2 是未命中输入，5 是命中输入。3 已包含思考，不再加 9 或 10。
  const cached=v[5]||0,input=(v[2]||0)+cached,thinking=v[9]||0,output=v[3]??(thinking+(v[10]||0));
  if(!input&&!output)return null;
  if((v[10]!=null && output!==thinking+v[10]) || thinking>output)return;
  return {key,index,model,input,output,thinking,cached,total:input+output};
}
function scan(file){
  // 字符串 URI + immutable 强制不创建锁、WAL 或共享内存。正在写入的 WAL 等待下次落库。
  const db=new DatabaseSync(pathToFileURL(file).href+'?mode=ro&immutable=1',{readOnly:true,allowExtension:false});
  const rows=[];let invalid=0,empty=0;
  try{
    db.exec('PRAGMA query_only=ON; PRAGMA trusted_schema=OFF; PRAGMA temp_store=MEMORY; PRAGMA cache_size=-640;');
    const tables=db.prepare("SELECT name FROM pragma_table_list WHERE schema='main' AND type='table' AND name IN ('gen_metadata','steps')").all();
    if(tables.length!==2)throw Error();
    for(const [table,field] of [['gen_metadata','data'],['steps','metadata']]){
      const cols=db.prepare("SELECT name FROM pragma_table_xinfo(?) WHERE hidden=0 AND name IN ('idx',?)").all(table,field);
      if(cols.length!==2)throw Error();
    }
    const timestamp=db.prepare('SELECT substr(metadata,1,20) AS t FROM main.steps WHERE idx=?');
    for(const entry of db.prepare("SELECT data FROM main.gen_metadata WHERE typeof(data)='blob' AND length(data)<=33554432").iterate()){
      try{
        const r=decode(entry.data);
        if(r===null){empty++;continue;}
        if(!r){invalid++;continue;}
        const at=stamp(timestamp.get(r.index)?.t);
        if(!at){invalid++;continue;}
        rows.push({key:r.key,model:r.model,date:day(at),input:r.input,output:r.output,thinking:r.thinking,cached:r.cached,total:r.total});
      }catch{invalid++;}
    }
    return {rows,invalid,empty};
  }finally{db.close();}
}
function dedup(batches){
  const seen=new Set(),result=new Map();
  let duplicate=0;
  for(const batch of batches)for(const r of batch.rows){
    if(seen.has(r.key)){duplicate++;continue;}
    seen.add(r.key);
    const k=r.date+r.model;
    if(!result.has(k))result.set(k,{date:r.date,channel:'agy',model:r.model,input:0,cached:0,output:0,total:0,thinking:0,calls:0});
    const a=result.get(k);a.calls++;
    for(const field of ['input','cached','output','total','thinking'])a[field]+=r[field];
  }
  return {days:[...result.values()],duplicate,calls:seen.size};
}
function provider(dirs=roots){
  let cache=new Map(),running;
  async function read(){
    const next=new Map(),list=[];
    let files=0,hits=0,skipped=0,pending=0,invalid=0,empty=0;
    for(const d of dirs){
      let paths;
      try{await checkPath(d,true);paths=await filesIn(d,/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\.db$/i);}
      catch{continue;}
      for(const path of paths){
        files++;
        try{
          const s=await fs.lstat(path,{bigint:true});
          if(!s.isFile()||s.nlink!==1n)throw Error();
          for(const ext of ['-wal','-shm','-journal']){
            const aux=await fs.lstat(path+ext).catch(e=>{if(e.code!=='ENOENT')throw e;});
            if(aux && (!aux.isFile() || aux.nlink!==1))throw Error();
            if(aux?.size && ext!=='-shm')pending++;
          }
          const key=[s.ino,s.size,s.mtimeNs].join('/');
          let batch=cache.get(path);
          if(batch?.key===key)hits++;
          else {
            const value=scan(path);
            const end=await fs.stat(path,{bigint:true});
            if(s.size!==end.size||s.mtimeNs!==end.mtimeNs)throw Error();
            batch={key,...value};
          }
          next.set(path,batch);list.push(batch);invalid+=batch.invalid;empty+=batch.empty;
        }catch{skipped++;}
      }
    }
    cache=next;
    return {...dedup(list),files,hits,skipped,pending,invalid,empty};
  }
  return ()=>running??(running=read().finally(()=>{running=null;}));
}
module.exports={decode,stamp,dedup,provider};
