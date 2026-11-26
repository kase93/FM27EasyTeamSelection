#!/usr/bin/env node
// Genera un dump.cs-like legible desde el Evidence de REA (inspect-il2cpp-metadata).
// Uso: node tools/dump_cs.js <evidence.json> [salida] [--rva]
//   --rva  añade el RVA del método como comentario (offset en GameAssembly.dll)
import { readFileSync, writeFileSync } from "node:fs";

const [, , evPath, outArg, ...flags] = process.argv;
if (!evPath) {
  console.error("uso: node tools/dump_cs.js <evidence.json> [salida] [--rva]");
  process.exit(1);
}
const withRva = flags.includes("--rva");
const outPath = outArg && !outArg.startsWith("--") ? outArg : "evidence/dump.txt";

const bundle = JSON.parse(readFileSync(evPath, "utf8"));
const nr = bundle.records[0].normalized_result;
const { types, methods, parameters, parameter_types, return_types, fields, field_types, properties, events, method_addresses } = nr;

const paramsByMethod = new Map();
parameters.forEach((p, i) => {
  if (!paramsByMethod.has(p.method)) paramsByMethod.set(p.method, []);
  paramsByMethod.get(p.method).push({ name: p.name, type: parameter_types[i]?.name ?? null });
});

const fieldsByType = new Map();
fields.forEach((f, i) => {
  if (!fieldsByType.has(f.declaring_type)) fieldsByType.set(f.declaring_type, []);
  fieldsByType.get(f.declaring_type).push({ name: f.name, type: field_types[i]?.name ?? null });
});
const propsByType = new Map();
properties.forEach((p) => {
  if (!propsByType.has(p.declaring_type)) propsByType.set(p.declaring_type, []);
  propsByType.get(p.declaring_type).push(p.name);
});
const evtsByType = new Map();
events.forEach((e) => {
  if (!evtsByType.has(e.declaring_type)) evtsByType.set(e.declaring_type, []);
  evtsByType.get(e.declaring_type).push(e.name);
});
const methodsByType = new Map();
const methodIndexByType = new Map();
methods.forEach((m, mi) => {
  if (!methodIndexByType.has(m.declaring_type)) methodIndexByType.set(m.declaring_type, []);
  methodIndexByType.get(m.declaring_type).push(mi);
});

const lines = [];
lines.push("// Dump IL2CPP de Football Manager 27 (global-metadata.dat v39 + GameAssembly.dll)");
lines.push(`// generado con REA inspect-il2cpp-metadata · metadata sha256 ${nr.artifact?.sha256 ?? "?"}`);
lines.push(`// binario sha256 ${nr.binary?.artifact?.sha256 ?? "?"} · image_base ${nr.binary?.image_base ?? "?"}`);
lines.push("// RVA = offset relativo a la imagen (address - image_base). Formato inspirado en Il2CppDumper.");
lines.push("");

for (let idx = 0; idx < types.length; idx++) {
  const t = types[idx];
  const full = (t.namespace ? t.namespace + "." : "") + t.name;
  const parent = t.declaring_type >= 0 ? " // nested in " + ((types[t.declaring_type].namespace ? types[t.declaring_type].namespace + "." : "") + types[t.declaring_type].name) : "";
  lines.push(`// Namespace: ${t.namespace || "<global>"}${parent}`);
  lines.push(`// index: ${idx}`);
  lines.push(`public class ${full}`);
  lines.push("{");
  for (const f of fieldsByType.get(idx) || []) lines.push(`\tpublic ${f.type ?? "?"} ${f.name};`);
  const ps = propsByType.get(idx);
  if (ps) for (const p of ps) lines.push(`\t// property: ${p}`);
  const es = evtsByType.get(idx);
  if (es) for (const e of es) lines.push(`\t// event: ${e}`);
  for (const mi of methodIndexByType.get(idx) || []) {
    const m = methods[mi];
    const rt = return_types[mi]?.name ?? "?";
    const ps2 = paramsByMethod.get(mi) || [];
    const addr = method_addresses[mi];
    // Solo RVA: el offset de fichero PE depende de las secciones y no se ha verificado aquí.
    const comment = withRva ? (addr.state === "code" ? ` // RVA: ${addr.rva}` : ` // ${addr.state}`) : "";
    lines.push(`\tpublic ${rt} ${m.name}(${ps2.map((p) => `${p.type ?? "?"} ${p.name}`).join(", ")});${comment}`);
  }
  lines.push("}");
  lines.push("");
}

writeFileSync(outPath, lines.join("\n"), "utf8");
console.error(`${types.length} tipos, ${methods.length} metodos -> ${outPath}`);
