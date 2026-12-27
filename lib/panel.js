'use strict';
const {day} = require('./common');
// 副屏只需要今天的合计及最新余额。不要把会话列表、图表历史传给常驻窗口。
function forPanel(packet) {
  const {name,at,ms,state,value:v}=packet;
  const out={name,at,ms,state,available:!!v};
  if (!v) return out;
  if (name==='agy') {
    out.available=!!v.current;
    out.balance=v.current || null;
    out.stale=v.failed;
  } else {
    const today=v.days.find(r=>r.date===day(at)) || {};
    if (name==='worker') out.available=v.reportsOK;
    const fields=name==='codex'?['input','cached','output','thinking','total']:['count','success','sent','received','coverage'];
    for (const k of fields) out[k]=today[k]??0;
  }
  return out;
}
module.exports={forPanel};
