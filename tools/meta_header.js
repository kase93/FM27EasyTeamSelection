// Lee el header de global-metadata.dat de IL2CPP e imprime versión y secciones.
const fs = require('fs');
const buf = fs.readFileSync(process.argv[2]);
const sanity = buf.readUInt32LE(0);
const version = buf.readInt32LE(4);
console.log('sanity = 0x' + sanity.toString(16), 'version =', version);
if (sanity !== 0xfab11baf) {
  console.error('¡Sanity incorrecto! No es global-metadata.dat');
  process.exit(1);
}
const names = [
  'stringLiteral', 'stringLiteralData', 'string', 'events', 'properties', 'methods',
  'parameterDefaultValues', 'fieldDefaultValues', 'fieldAndParameterDefaultValueData',
  'fieldMarshaledSizes', 'parameters', 'fields', 'genericParameters',
  'genericParameterConstraints', 'genericContainers', 'nestedTypes', 'interfaces',
  'vtableMethods', 'interfaceOffsets', 'typeDefinitions', 'images', 'assemblies',
  'fieldRefs', 'referencedAssemblies', 'attributeData', 'attributeDataRange',
  'unresolvedVirtualCallParameterTypes', 'unresolvedVirtualCallParameterRanges',
  'windowsRuntimeTypeNames', 'windowsRuntimeStrings', 'exportedTypeDefinitions',
];
let o = 8;
let i = 0;
const rows = [];
while (o + 8 <= buf.length && i < 40) {
  const off = buf.readInt32LE(o);
  const size = buf.readInt32LE(o + 4);
  o += 8;
  const label = names[i] || `#${i}`;
  const valid = off > 0 && off < buf.length && size >= 0 && off + size <= buf.length;
  rows.push({ i, label, off, size, valid, need16: size % 16, need12: size % 12 });
  i++;
  // heurística de fin: tras 'assemblies' los offsets se vuelven incoherentes
  if (!valid && i > 20) break;
}
for (const r of rows) {
  console.log(
    `${String(r.i).padStart(2)} ${r.label.padEnd(34)} off=${String(r.off).padStart(9)} size=${String(r.size).padStart(8)} ` +
      `valid=${r.valid ? 'y' : 'N'} %16=${r.need16} %12=${r.need12}`
  );
}
console.log('bytes restantes tras secciones:', buf.length - o);
