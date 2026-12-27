'use strict';
const $=id=>document.getElementById(id);
const dateOf=t=>new Date(t+28800000).toISOString();
const day=t=>dateOf(t).slice(0,10);
const hm=t=>dateOf(t).slice(11,16);
const md=t=>dateOf(t).slice(5,10).replace('-','/');
const fmtTime=t=>dateOf(t).slice(11,19);
const num=n=>Number.isFinite(n)?n.toLocaleString('zh-CN'):'—';
const pct=(n,d,dec=1)=>d>0?(100*n/d).toFixed(dec).replace(/\.0+$/,'')+'%':'—';
const percent=b=>b?b.pct.toFixed(1).replace(/\.0$/,'')+'%':'—';
const icon=name=>`<svg class="ico" aria-hidden="true"><use href="#${name}"/></svg>`;
const dot=k=>`<i class="dot ${k}"></i>`;
const empty=s=>`<div class="empty">${s}</div>`;
const wait='正在采集…';
const state={range:7,period:'5',view:'day',mode:'tasks',lowOnly:false,loading:false,asOf:Date.now()};
const data={},health={};
const labels={agy:'大号',codex:'Codex',worker:'力工'};
function inRange(d,n=state.range) {
  return d<=day(state.asOf) && (!n || d>=day(state.asOf-(n-1)*86400000));
}
function sum(rows) {
  const out={};
  for (const r of rows) for (const [k,v] of Object.entries(r)) {
    if (Number.isFinite(v)) out[k]=(out[k]||0)+v;
  }
  return out;
}
function totals(list,fields) {
  return Object.assign(Object.fromEntries(fields.split(' ').map(k=>[k,0])),sum(list));
}
const codexTotal=rows=>totals(rows,'input cached output thinking total');
const workerTotal=rows=>totals(rows,'count success failure cancel other helium neon unknown tools durations duration retries sent received coverage recycle park estimated');
const low=row=>row.input>0 && row.cached/row.input<.5;
function meter(value,cls='teal') {
  const width=Math.max(0,Math.min(100,Number.isFinite(value)?value:0));
  return `<span class="meter"><i class="${cls}" data-width="${width}"></i></span>`;
}
function widths() {
  document.querySelectorAll('[data-width]').forEach(el=>{el.style.width=el.dataset.width+'%';});
}
function speed(ms) {
  return ms>=1000?(ms/1000).toFixed(1)+' 秒':ms+' 毫秒';
}
function updateHealth() {
  let status='',details='';
  for(const [name,label] of Object.entries(labels)) {
    const info=health[name],v=data[name],t=info?speed(info.ms):'采集中';
    const c=!info?'grayFill':info.state==='ok'?'teal':info.state==='partial'?'amber':'red';
    let message='等待响应';
    if (info) {
      if (info.state==='error') message=v?.timeout?'查询超时':v?.failed?'查询失败':'暂时不可用';
      else if (name==='agy') message=v.saveError?'快照读写失败':v.partial?'部分额度未提供':`已保存 ${v.rows.length} 个快照，同分钟只记一次`;
      else if (name==='codex') message=`共 ${v.files} 个文件，复用 ${v.hit} 个索引`;
      else message=!v.reportsOK?'报告暂不可用':!v.eventsOK?'回收与归位记录不可用':`已汇总 ${num(workerTotal(v.days).count)} 份派单报告`;
      if (v?.skipped) message+=`，跳过 ${v.skipped} 条无效记录`;
    }
    status+=`<span>${dot(c)}${label}<em>${info?.state==='error'?'不可用':info?.state==='partial'?'不完整':t}</em></span>`;
    details+=`<div class="statusRow"><div><b>${dot(c)}　${label}</b><p>${message}</p></div><span>${t}</span></div>`;
  }
  $('status').innerHTML=status;
  $('statusBox').innerHTML=details;
}
function summary() {
  const a=data.agy?.current;
  $('stale').textContent=data.agy?.failed?(a?'上次快照':'暂不可用'):'';
  $('quickAgy').innerHTML=`<div class="matrix"><span></span><span>5 小时</span><span>每周</span>
    <span class="lineName">${dot('teal')}Gemini</span><b>${percent(a?.gemini5)}</b><b>${percent(a?.geminiWeek)}</b>
    <span class="lineName">${dot('violet')}Claude 与 GPT</span><b>${percent(a?.claude5)}</b><b>${percent(a?.claudeWeek)}</b></div>`;
  const c=data.codex?codexTotal(data.codex.days.filter(r=>inRange(r.date,1))):null;
  const w=data.worker?.reportsOK?workerTotal(data.worker.days.filter(r=>inRange(r.date,1))):null;
  function hero(amount,unit,label,n,d) {
    return `<div class="big">${num(amount)}<small>${unit}</small></div>
      <div class="statFoot">${label}<strong>${pct(n,d)}</strong>${meter(n/d*100)}</div>`;
  }
  $('quickCodex').innerHTML=hero(c?.total,'Token','缓存命中率',c?.cached,c?.input);
  $('quickWorker').innerHTML=hero(w?.count,'单','成功率',w?.success,w?.count);
  widths();
}
function countdown(reset,now=Date.now()) {
  if (!reset) return '未提供重置时间';
  let n=Math.ceil((reset-now)/1000);
  if (n<=0) return '已到重置时间，请刷新';
  const days=Math.floor(n/86400),h=Math.floor(n/3600)%24,m=Math.floor(n/60)%60;
  return '还剩 '+(days?days+' 天 ':'')+(days||h?h+' 小时 ':'')+(days?'':m+' 分 ')+(days||h?'':n%60+' 秒');
}
function tick() {
  const t=Date.now();
  $('clock').textContent=fmtTime(t);
  $('date').textContent=day(state.asOf).replace(/-/,' 年 ').replace(/-/,' 月 ')+' 日　星期'+'日一二三四五六'[new Date(state.asOf+28800000).getUTCDay()];
  if (day(t)!==day(state.asOf) && !state.loading) $('updated').textContent='日期已变，请刷新';
  document.querySelectorAll('[data-reset]').forEach(el=>{el.textContent=countdown(Number(el.dataset.reset),t);});
}
function balance() {
  const v=data.agy,a=v?.current;
  const tips=[];
  if (health.agy && (!v || v.failed)) {
    tips.push((v?.timeout?'大号查询超时。':'大号暂时无法查询。')+(a?`当前显示 ${md(a.at)} ${hm(a.at)} 的快照。`:'暂无可用快照。'));
  }
  if (v?.partial) tips.push('部分额度未返回，已用横线标记。');
  if (v?.saveError) tips.push('快照读写失败，当前查询结果仍可查看。');
  $('balanceTip').hidden=!tips.length;
  $('balanceTip').textContent=tips.join(' ');
  function group(k,cls,name) {
    const quota=(b,label)=>`<div class="quota"><span>${label}</span>${meter(b?.pct,cls)}<strong>${percent(b)}</strong><div class="reset">${b?.reset?
      `${md(b.reset)} ${hm(b.reset)} 重置<span data-reset="${b.reset}">${countdown(b.reset)}</span>`:
      b?'未提供重置时间':health.agy?'暂无额度数据':wait}</div></div>`;
    return `<div class="group"><div class="lineName">${dot(cls)}${name}</div>${quota(a?.[k+'5'],'5 小时')}${quota(a?.[k+'Week'],'每周')}</div>`;
  }
  $('groups').innerHTML=group('gemini','teal','Gemini')+group('claude','violet','Claude 与 GPT');
  widths();plot();
}
function plot() {
  const el=$('balancePlot');
  const series=[['gemini'+state.period,'#09a894','Gemini'],['claude'+state.period,'#7765e8','Claude 与 GPT']];
  const samples=(data.agy?.rows||[]).filter(x=>inRange(day(x.at)) && series.some(([key])=>x[key]));
  const total=samples.length;
  $('trendNote').textContent=total>1?`共 ${num(total)} 个快照 · 每分钟最多记录一次，点选查看详情`:
    total?'已有 1 个快照 · 下一分钟刷新后可连成走势线':'成功刷新后记录余额快照，每分钟最多一次';
  if (!total) {el.innerHTML=empty(health.agy?'所选时段还没有余额快照':wait);return;}
  const W=el.clientWidth,H=el.clientHeight;
  const x0=43,x1=W-19,y0=12,y1=H-29;
  const first=samples[0].at,last=samples.at(-1).at;
  const x=at=>total===1?(x0+x1)/2:x0+(at-first)/(last-first)*(x1-x0);
  const y=v=>y1-v/100*(y1-y0);
  let html='';
  for (const v of [0,25,50,75,100]) {
    html+=`<line x1="${x0}" x2="${x1}" y1="${y(v)}" y2="${y(v)}" class="guide"/><text x="${x0-8}" y="${y(v)+4}" text-anchor="end">${v}%</text>`;
  }
  const n=total===1?1:Math.min(total,Math.max(2,Math.floor((x1-x0)/85)));
  for (let i=0;i<n;i++) {
    const t=n===1?first:first+(last-first)*i/(n-1);
    const s=last-first>=86400000?md(t):hm(t);
    html+=`<text x="${x(t)}" y="${H-5}" text-anchor="middle">${s}</text>`;
  }
  for (const [key,color] of series) {
    let points=[],path='',area='';
    function finish() {
      if (!points.length) return;
      const curve='M'+points.map(([a,b])=>a+','+b).join(' L');
      path+=curve;
      area+=curve+` L${points.at(-1)[0]},${y1} L${points[0][0]},${y1} Z`;
      points=[];
    }
    for (const row of samples) {
      if (row[key]) points.push([x(row.at),y(row[key].pct)]);
      else finish();
    }
    finish();
    html+=`<defs><linearGradient id="grad${key}" x2="0%" y2="100%"><stop stop-color="${color}" stop-opacity=".11"/><stop offset="1" stop-color="${color}" stop-opacity="0"/></linearGradient></defs>
      <path d="${area}" fill="url(#grad${key})"/><path d="${path}" stroke="${color}" stroke-width="2.5" stroke-linejoin="round" fill="none"/>`;
    for (const r of (total>24?[samples.at(-1)]:samples)) {
      if (!r[key]) continue;
      const cx=x(r.at),cy=y(r[key].pct);
      html+=`<circle cx="${cx}" cy="${cy}" r="5" stroke="#fff" stroke-width="2" fill="${color}"/>`;
      if (total===1) {
        const side=key.startsWith('gemini');
        html+=`<circle cx="${cx}" cy="${cy}" r="10" fill="${color}" opacity=".12"/><text x="${cx+(side?14:-14)}" y="${cy+4}" text-anchor="${side?'start':'end'}" font-weight="600">${percent(r[key])}</text>`;
      }
    }
  }
  el.innerHTML=`<svg viewBox="0 0 ${W} ${H}" aria-label="余额变化图，可用左右方向键浏览" tabindex="0" role="img">${html}<line id="cursor" x1="0" x2="0" y1="${y0}" y2="${y1}" stroke="#8da1bf" stroke-dasharray="3 4" visibility="hidden"/></svg>`;
  const svg=el.firstChild,tip=$('tooltip');
  let active=total-1;
  function point(i) {
    active=i;
    const row=samples[i],offset=x(row.at),rect=svg.getBoundingClientRect();
    $('cursor').setAttribute('transform','translate('+offset+' 0)');
    $('cursor').setAttribute('visibility','visible');
    tip.textContent=[md(row.at)+' '+fmtTime(row.at),...series.map(([k,,name])=>name+'   '+percent(row[k]))].join('\n');
    tip.hidden=false;
    tip.style.left=Math.max(5,Math.min(innerWidth-tip.offsetWidth-8,rect.left+offset+14))+'px';
    tip.style.top=Math.max(5,Math.min(innerHeight-tip.offsetHeight-8,rect.top+26))+'px';
  }
  svg.onpointermove=svg.onclick=e=>{
    const target=e.clientX-svg.getBoundingClientRect().left;
    let l=0,r=total-1;
    while(l<r) {const m=(l+r)>>1;if (x(samples[m].at)<target) l=m+1;else r=m;}
    point(l && Math.abs(x(samples[l-1].at)-target)<Math.abs(x(samples[l].at)-target)?l-1:l);
  };
  svg.onkeydown=e=>{if (['ArrowLeft','ArrowRight'].includes(e.key)){e.preventDefault();point(Math.max(0,Math.min(total-1,active+(e.key==='ArrowLeft'?-1:1))));}};
  svg.onblur=svg.onpointerleave=()=>{tip.hidden=true;$('cursor').setAttribute('visibility','hidden');};
}

function stats(entries) {
  return '<div class="stats">'+entries.map(([k,v,c])=>`<div>${k}<strong class="${c||''}">${v}</strong></div>`).join('')+'</div>';
}
function table(head,body) {
  if (!body.length) return empty('所选范围没有记录');
  return `<div class="tableWrap"><table><thead><tr>${head.map(h=>`<th scope="col">${h}</th>`).join('')}</tr></thead><tbody>${body.map(r=>'<tr>'+r.map(v=>'<td>'+v+'</td>').join('')+'</tr>').join('')}</tbody></table></div>`;
}
function tabButton(value,label,active) {
  return `<button data-value="${value}" aria-pressed="${value===active}">${label}</button>`;
}
function codex() {
  const body=$('codexBody'),v=data.codex;
  if (!v) {
    $('sessionCount').textContent='';
    body.innerHTML=empty(health.codex?'会话统计暂不可用，稍后可再次刷新。':wait);return;
  }
  const days=v.days.filter(r=>inRange(r.date)).reverse();
  const sessions=v.sessions.map(s=>{
    const selected=s.days.filter(r=>inRange(r.date));
    return selected.length?{id:s.id,first:s.first,...codexTotal(selected)}:null;
  }).filter(Boolean);
  const isSession=state.view==='session';
  const rows=isSession?sessions.filter(s=>!state.lowOnly || low(s)):days;
  const all=codexTotal(days);
  const flagged=sessions.filter(low).length;
  $('sessionCount').textContent=`${num(sessions.length)} 个会话`;
  const tag=`<button class="link" id="showLow">查看 ${flagged} 个低命中会话</button>`;
  const toggle=`<label class="filterLabel"><input id="lowOnly" type="checkbox" ${state.lowOnly?'checked':''}>只看命中率低于 50% 的会话（${flagged}）</label>`;
  body.innerHTML=(v.skipped?`<div class="tip">有 ${v.skipped} 个会话文件暂时无法统计。</div>`:'')+
    stats([['总消耗 · Token',num(all.total)],['输入',num(all.input)],['缓存命中',num(all.cached)],['缓存命中率',pct(all.cached,all.input,2),'good'],['输出',num(all.output)]])+
    `<div class="rowsFoot"><span><b>${isSession?'会话明细':'每日明细'}</b>　单位为 Token</span>${isSession?toggle:flagged?tag:'没有命中率低于 50% 的会话'}</div>`+
    table([isSession?'会话编号 / 首次计量':'日期','输入','缓存命中','缓存命中率','输出','思考','总消耗'],rows.map(r=>{
      const flag=isSession && low(r);
      const id=isSession?`${r.id}<small>${md(r.first)} ${hm(r.first)}</small>`:r.date;
      return [id,num(r.input),num(r.cached),
        `<div class="rate ${flag?'warn':''}">${flag?'偏低':''}${meter(100*r.cached/r.input,flag?'amber':'teal')}<b>${pct(r.cached,r.input,2)}</b></div>`,
        num(r.output),num(r.thinking),num(r.total)];
    }))+
    `<div class="note">${icon('info')}缓存命中率 = 缓存命中 ÷ 输入。输入已含缓存，输出已含思考，总消耗不会重复相加。</div>`;
  if ($('lowOnly')) $('lowOnly').onchange=e=>{state.lowOnly=e.target.checked;codex();};
  if ($('showLow')) $('showLow').onclick=()=>{state.lowOnly=true;select('view','session');};
  widths();
}
function bytes(n) {
  if (!Number.isFinite(n)) return '—';
  const k=n>=1048576?2:n>=1024?1:0;
  return num(+(n/1024**k).toFixed(2))+' '+['字节','KB','MB'][k];
}
function duration(r) {
  if (!r.durations) return '—';
  const sec=Math.round(r.duration/r.durations/1000);
  return sec>=60?Math.floor(sec/60)+' 分 '+sec%60+' 秒':sec+' 秒';
}
function distribution(title,r,keys,share) {
  const segments=keys.filter(([k])=>r[k]).map(([k,,color])=>`<i data-width="${100*r[k]/r.count}" class="${color}"></i>`).join('');
  const label=keys.map(([k,name,c])=>`<div class="keyText">${dot(c)}${name} <b>${num(r[k])}${share?' · '+pct(r[k],r.count):''}</b></div>`).join('');
  return `<div><h3>${title}</h3><div class="distribution">${segments}</div><div class="segmentLabel">${label}</div></div>`;
}
function worker() {
  const body=$('workerBody'),v=data.worker;
  if (!v) {body.innerHTML=empty(health.worker?'派单与归位记录暂不可用，稍后可再次刷新。':wait);return;}
  const days=v.days.filter(r=>inRange(r.date)).reverse();
  const a=workerTotal(days),ok=v.reportsOK,ops=v.eventsOK;
  const trips=r=>r.coverage || r.sent || r.received;
  const size=(r,k)=>trips(r)?bytes(k?r[k]:r.sent+r.received):'—';
  const msg=[];
  if (!ok) msg.push('派单报告暂不可用，仍可查看回收和归位记录。');
  if (!ops) msg.push('回收与归位记录暂不可用。');
  if (v.skipped) msg.push(`已跳过 ${v.skipped} 条无法解析的记录。`);
  const results=[['success','成功','teal'],['failure','失败','red'],['cancel','取消','amber'],['other','待确认','grayFill']];
  const models=[['helium','Helium','blue'],['neon','Neon','violet']];
  if (a.unknown) models.push(['unknown','未注明','grayFill']);
  const tasks=state.mode==='tasks';
  const workTable=table(['日期','总单数','成功 / 失败 / 取消','待确认','成功率','Helium 占比','Neon 占比','平均耗时'],
    days.filter(r=>r.count).map(r=>[r.date,num(r.count),
      `<b class="good">${r.success}</b>　/　${r.failure}　/　${r.cancel}`,r.other,pct(r.success,r.count),
      pct(r.helium,r.count),pct(r.neon,r.count),duration(r)]));
  const metrics=table(['日期','工具调用','请求发送','响应接收','双向合计','限流重试','自动回收','安全归位'],
    days.map(r=>[r.date,ok?num(r.tools):'—',size(r,'sent'),size(r,'received'),size(r),ok?num(r.retries):'—',
      ops?num(r.recycle):'—',ops?num(r.park):'—']));
  body.innerHTML=(msg.length?`<div class="tip">${msg.join(' ')}</div>`:'')+
    stats([['承接总数',ok?num(a.count)+' <small>单</small>':'—'],['成功率',ok?pct(a.success,a.count):'—','good'],
      ['平均耗时',duration(a)],['工具调用',ok?num(a.tools)+' <small>次</small>':'—'],['双向传输',size(a)]])+
    (ok && a.count?`<div class="split">${distribution('派单结果',a,results,false)}${distribution('使用的模型',a,models,true)}</div>`:'')+
    `<div class="between workerTabs">
      <div class="switch" id="mode" role="group" aria-label="力工每日明细">${tabButton('tasks','每日派单',state.mode)}${tabButton('traffic','传输与维护',state.mode)}</div>
      <div class="mini">限流重试 ${ok?a.retries:'—'} 次　·　自动回收 ${ops?a.recycle:'—'} 次　·　安全归位 ${ops?a.park:'—'} 次</div></div>`+
    (tasks && ok?workTable:metrics)+
    `<div class="note">${tasks && ok?'成功率按明确成功单数 ÷ 总单数计算。待确认含等待输入、人工处理和完成后未回报的任务。':'双向传输为 MCP 请求与响应字节之和。缺少记录的项目不计入合计。'}${a.estimated?'其中 '+a.estimated+' 单按报告修改日期归类。':''}</div>`+
    (a.count && a.coverage<a.count?`<div class="note">${a.count} 单中有 ${a.coverage} 单记录了双向字节，传输合计仅含已记录的数据。</div>`:'');
  widths();
}
function select(key,value) {
  state[key]=key==='range'?Number(value):value;
  $(key).querySelectorAll('button').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.value===value)));
  if (key==='period') plot();
  if (key==='view') codex();
  if (key==='mode') worker();
  if (key==='range') {plot();codex();worker();}
}
document.addEventListener('click',e=>{
  const b=e.target.closest('button[data-value]');
  if (b) select(b.parentNode.id,b.dataset.value);
  if (!e.target.closest('#sources')) $('sources').open=false;
});
document.addEventListener('keydown',e=>{if (e.key==='Escape') {$('sources').open=false;$('tooltip').hidden=true;}});
function update(name,packet) {
  data[name]=packet.value;
  health[name]=packet;
  state.asOf=packet.at;
  updateHealth();summary();
  ({agy:balance,codex,worker})[name]();
}
async function refresh() {
  if (state.loading) return;
  state.loading=true;
  $('refreshBtn').disabled=true;
  $('refreshBtn').querySelector('span').textContent='刷新中';
  $('updated').textContent='正在采集';
  for (const name in labels) delete health[name];
  updateHealth();
  const controller=new AbortController();
  const timeout=setTimeout(()=>controller.abort(),15000);
  try {
    const res=await fetch('/api/refresh',{method:'POST',headers:{'X-Ledger':'refresh'},signal:controller.signal});
    if (!res.ok) throw Error();
    const stream=res.body.pipeThrough(new TextDecoderStream()).getReader();
    let buf='';
    for (;;) {
      const {value,done}=await stream.read();
      if (done) break;
      buf+=value;
      const lines=buf.split('\n');
      buf=lines.pop();
      for (const line of lines) {
        if (!line) continue;
        const packet=JSON.parse(line);
        if (Object.hasOwn(labels,packet.name)) update(packet.name,packet);
      }
    }
    if (Object.keys(health).length!==3) throw Error();
    $('updated').textContent='上次刷新 '+fmtTime(Date.now());
  } catch {
    $('updated').textContent='连接中断，请重新打开看板';
    for (const name in labels) if (!health[name]) update(name,{state:'error',ms:0,value:null,at:Date.now()});
  } finally {
    clearTimeout(timeout);
    state.loading=false;
    $('refreshBtn').disabled=false;
    $('refreshBtn').querySelector('span').textContent='立即刷新';
    tick();
  }
}
function waves() {
  let lines='<defs><linearGradient id="silk"><stop stop-color="#47e1d3" stop-opacity="0"/><stop offset=".47" stop-color="#5291fc" stop-opacity=".45"/><stop offset=".78" stop-color="#9b8dff" stop-opacity=".65"/><stop offset="1" stop-color="#53e6d8"/></linearGradient></defs>';
  for(let i=0;i<38;i++) {
    lines+=`<path d="M 140 ${245+i*2} C 505 ${285-i*3.2} 530 ${142+i*6.1} 850 ${264+i*1.7} S 1240 ${255-i*5.2} 1450 ${54+i*5}" stroke="url(#silk)" stroke-width="1.1" fill="none" opacity="${.32-i*.004}"/>`;
  }
  $('waves').innerHTML=lines;
}
const links=[...document.querySelectorAll('nav a')];
function scrollNav() {
  $('tooltip').hidden=true;
  const active=window.scrollY+innerHeight>=document.documentElement.scrollHeight-3?links.at(-1):
    links.filter(a=>document.querySelector(a.hash).getBoundingClientRect().top<130).at(-1)||links[0];
  links.forEach(a=>a.classList.toggle('active',a===active));
}
window.addEventListener('scroll',scrollNav,{passive:true});
new ResizeObserver(plot).observe($('balancePlot'));
$('refreshBtn').onclick=refresh;
waves();tick();summary();balance();codex();worker();refresh();
setInterval(tick,1000);
