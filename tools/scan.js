// Escáner de strings ASCII/UTF-8 en binarios, sin dependencias.
// uso: node scan.js <archivo> <regex> [minLen]
const fs = require('fs');
const [, , file, pattern, minLenArg] = process.argv;
const minLen = Number(minLenArg || 5);
const re = new RegExp(pattern, 'i');
const buf = fs.readFileSync(file);
const out = new Set();
let start = -1;
for (let i = 0; i <= buf.length; i++) {
  const b = i < buf.length ? buf[i] : 0;
  const printable = b >= 0x20 && b < 0x7f;
  if (printable) {
    if (start < 0) start = i;
  } else {
    if (start >= 0 && i - start >= minLen) {
      const s = buf.toString('latin1', start, i);
      if (re.test(s)) out.add(s);
    }
    start = -1;
  }
}
for (const s of [...out].sort()) console.log(s);
console.error(`[${out.size} coincidencias en ${file}]`);
