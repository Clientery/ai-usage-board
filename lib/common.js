'use strict';
const fs = require('node:fs/promises');
const os = require('node:os');
const path = require('node:path');
const roots = Object.freeze({
  codex: process.env.LEDGER_CODEX_DIR || path.join(os.homedir(), '.codex', 'sessions'),
  agy: process.env.LEDGER_AGY_BIN || path.join(process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local'), 'agy', 'bin', 'agy.exe'),
  reports: process.env.LEDGER_GEMLATCH_REPORTS || '',
  events: process.env.LEDGER_GEMLATCH_EVENTS || '',
  data: path.join(__dirname, '..', 'data')
});
const day = t => new Date(t + 28800000).toISOString().slice(0, 10);
const nonneg = n => Number.isSafeInteger(n) && n >= 0;
const time = s => typeof s === 'string' && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?(?:Z|[+-]\d\d:\d\d)$/i.test(s) ? Date.parse(s) : NaN;

// 拒绝来源路径上的目录联接和软链接。只允许固定根目录及下方逐级筛选的文件。
async function checkPath(p, directory=false) {
  const abs = path.resolve(p);
  let cur = path.parse(abs).root;
  for (const part of abs.slice(cur.length).split(path.sep)) {
    cur = path.join(cur, part);
    const stat = await fs.lstat(cur);
    if (stat.isSymbolicLink() || ((cur !== abs || directory) ? !stat.isDirectory() : !stat.isFile() || stat.nlink > 1)) {
      throw Error('路径不符合要求');
    }
  }
}
async function filesIn(dir, pattern, directory=false) {
  return (await fs.readdir(dir, {withFileTypes:true})).filter(e =>
    (directory ? e.isDirectory() : e.isFile()) && pattern.test(e.name)
  ).map(e => path.join(dir,e.name));
}

// 只在本次运行期间缓存白名单内的汇总数据。改写、截断、同大小更新都会重新核算。
function indexed(scan) {
  let cache = new Map();
  return async function (files) {
    const next = new Map(), items = [];
    let hit = 0, skipped = 0;
    for (const file of files) {
      try {
        const s = await fs.lstat(file, {bigint:true});
        if (!s.isFile() || s.nlink !== 1n) throw Error();
        const key = [s.size,s.mtimeNs,s.ino].join(':');
        const old = cache.get(file);
        let value;
        if (old?.key === key) { hit++; value = old.value; }
        else value = await scan(file,Number(s.mtimeMs));
        next.set(file,{key,value});
        items.push(value);
      } catch { skipped++; }
    }
    cache = next;
    return {items, hit, skipped};
  };
}
module.exports = {roots,day,time,nonneg,checkPath,filesIn,indexed};
