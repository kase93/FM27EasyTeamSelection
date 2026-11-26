// Tokeniza identificadores C# (.NET/IL2CPP) en binarios y filtra por regex.
// uso: node tokens.js <archivo> <regex> [minLen]
const fs = require('fs');
const [, , file, pattern, minLenArg] = process.argv;
const minLen = Number(minLenArg || 4);
const re = new RegExp(pattern, 'i');
const buf = fs.readFileSync(file);
const s = buf.toString('latin1');
const tokRe = /[A-Za-z_][A-Za-z0-9_`<>]{3,120}/g;
const out = new Map();
let m, n = 0;
while ((m = tokRe.exec(s)) !== null) {
  const t = m[0];
  if (t.length < minLen) continue;
  n++;
  if (re.test(t)) out.set(t, (out.get(t) || 0) + 1);
}
const rows = [...out.entries()].sort((a, b) => a[0].localeCompare(b[0]));
for (const [t, c] of rows) console.log(`${t}\t${c}`);
console.error(`[${rows.length} tokens únicos de ${out.size} / ${n} escaneados en ${file}]`);
