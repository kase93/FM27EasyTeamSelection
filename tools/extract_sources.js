// Extrae rutas de fuentes .cs del archivo il2cpp.usym (o cualquier binario)
const fs = require('fs');
const OUT = process.argv[3] || 'si_sources.txt';
const s = fs.readFileSync(process.argv[2]).toString('latin1');
const re = /[A-Za-z0-9_.\\/-]*\.cs\b/g;
const set = new Set();
let m;
while ((m = re.exec(s)) !== null) {
  const p = m[0].replace(/\\/g, '/');
  if (p.length > 6) set.add(p);
}
const arr = [...set].sort();
fs.writeFileSync(OUT, arr.join('\n'));
console.log('total', arr.length);
const pk = {};
for (const p of arr) {
  const parts = p.split('/');
  const i = parts.indexOf('packages');
  const k = i >= 0 ? parts[i + 1] : '(asm)';
  pk[k] = (pk[k] || 0) + 1;
}
console.log(
  Object.entries(pk)
    .sort((a, b) => b[1] - a[1])
    .slice(0, 70)
    .map(([k, v]) => `${v}\t${k}`)
    .join('\n')
);
