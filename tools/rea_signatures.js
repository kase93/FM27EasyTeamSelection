#!/usr/bin/env node
// Extrae firmas C#-like del Evidence de REA (inspect-il2cpp-metadata).
// Uso: node tools/rea_signatures.js <evidence.json> <regex-tipos> [--json]
// Imprime tipos, campos, metodos (retorno + parametros) y RVA de cada metodo.
import { readFileSync } from "node:fs";

const [, , evPath, pattern, ...flags] = process.argv;
if (!evPath || !pattern) {
  console.error('uso: node tools/rea_signatures.js <evidence.json> "<regex>" [--json]');
  process.exit(1);
}
const asJson = flags.includes("--json");
const re = new RegExp(pattern, "i");

const bundle = JSON.parse(readFileSync(evPath, "utf8"));
const nr = bundle.records[0].normalized_result;
const { types, methods, parameters, parameter_types, return_types, fields, field_types, properties, events, method_addresses } = nr;

const typeAt = (i) => types[i] || null;
const fullName = (t) => (t.namespace ? t.namespace + "." : "") + t.name;

// Un método pertenece a un tipo si declaring_type apunta a su índice.
const selected = [];
types.forEach((t, idx) => { if (re.test(t.name) || re.test(fullName(t))) selected.push(idx); });
selected.sort((a, b) => a - b);

// Índice de parámetros por método (parameters es un array global plano).
const paramsByMethod = new Map();
parameters.forEach((p, i) => {
  if (!paramsByMethod.has(p.method)) paramsByMethod.set(p.method, []);
  paramsByMethod.get(p.method).push({ name: p.name, type: parameter_types[i] });
});

const out = [];
for (const idx of selected) {
  const t = types[idx];
  const decl = {
    index: idx,
    namespace: t.namespace,
    name: t.name,
    parent: t.declaring_type >= 0 ? fullName(typeAt(t.declaring_type)) : null,
    fields: [],
    properties: [],
    events: [],
    methods: [],
  };
  fields.forEach((f, i) => {
    if (f.declaring_type === idx) decl.fields.push({ name: f.name, type: field_types[i] });
  });
  properties.forEach((p) => { if (p.declaring_type === idx) decl.properties.push(p.name); });
  events.forEach((e) => { if (e.declaring_type === idx) decl.events.push(e.name); });
  methods.forEach((m, mi) => {
    if (m.declaring_type !== idx) return;
    const rt = return_types[mi];
    const ps = paramsByMethod.get(mi) || [];
    const addr = method_addresses[mi];
    decl.methods.push({
      name: m.name,
      returns: rt.name ?? null,
      params: ps.map((p) => ({ type: p.type?.name ?? null, name: p.name })),
      address: addr.address,
      rva: addr.rva,
      state: addr.state,
    });
  });
  out.push(decl);
}

if (asJson) {
  console.log(JSON.stringify(out, null, 1));
  process.exit(0);
}

for (const d of out) {
  console.log(`\n### [${d.index}] ${(d.namespace ? d.namespace + "." : "") + d.name}${d.parent ? "  (nested in " + d.parent + ")" : ""}`);
  if (d.fields.length) {
    console.log("  // campos");
    for (const f of d.fields) console.log(`  ${f.type?.name ?? f.type?.type ?? "?"} ${f.name};`);
  }
  if (d.properties.length) console.log("  // propiedades: " + d.properties.join(", "));
  if (d.events.length) console.log("  // eventos: " + d.events.join(", "));
  if (d.methods.length) console.log("  // metodos");
  for (const m of d.methods) {
    const sig = `${m.returns ?? "?"} ${m.name}(${m.params.map((p) => `${p.type ?? "?"} ${p.name}`).join(", ")})`;
    const loc = m.state === "code" ? `RVA ${m.rva}` : m.state;
    console.log(`  ${sig}   [${loc}]`);
  }
}
console.error(`\n(${out.length} tipos coincidentes)`);
