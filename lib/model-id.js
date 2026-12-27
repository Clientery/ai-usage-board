'use strict';
// 仅用于计量事件的模型字段。先限定长度、字节和模型系列，拒绝自由文本。
function modelId(raw){
  if(!raw || !raw.length || raw.length>56 || !raw.every(b=>
    (b>=48&&b<=57)||(b>=65&&b<=90)||(b>=97&&b<=122)||b===45||b===46))return;
  const id=Buffer.from(raw.buffer,raw.byteOffset,raw.byteLength).toString('ascii').toLowerCase();
  if(/^(?:gemini|claude|gpt|chatgpt|codex|astra|o\d+)(?:[-.][a-z0-9]{1,16}){0,10}$/.test(id))return id;
}
module.exports={modelId};
