// Agrupa rutas por prefijo de directorio (para explorar el árbol de fuentes)
const fs = require('fs');
const lines = fs.readFileSync(process.argv[2], 'utf8').split('\n').filter(Boolean);
const depth = Number(process.argv[3] || 3);
const key = (p) => {
  const parts = p.split('/').filter(Boolean);
  const i = parts.findIndex((x) => x === 'work');
  const base = i >= 0 ? parts.slice(i + 1) : parts; // quita /TeamCity/work/<build>
  return base.slice(0, depth).join('/');
};
const counts = new Map();
for (const l of lines) counts.set(key(l), (counts.get(key(l)) || 0) + 1);
const filter = process.argv[4] ? new RegExp(process.argv[4], 'i') : null;
[...counts.entries()]
  .filter(([k]) => !filter || filter.test(k))
  .sort((a, b) => b[1] - a[1])
  .forEach(([k, v]) => console.log(`${v}\t${k}`));
