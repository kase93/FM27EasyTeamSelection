#!/usr/bin/env node
// Activa/desactiva los volcados de diagnóstico del plugin en la config de BepInEx.
// Uso: node tools/probe_switch.mjs on|off
import { readFileSync, writeFileSync, existsSync } from "node:fs";

const cfg = "C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/BepInEx/config/projectfm.quickpick.cfg";
const want = (process.argv[2] || "").toLowerCase();

if (want !== "on" && want !== "off") {
  console.error("uso: node tools/probe_switch.mjs on|off");
  process.exit(1);
}
if (!existsSync(cfg)) {
  console.error("no existe la config: " + cfg + " (arranca el juego una vez con el plugin)");
  process.exit(1);
}

const text = readFileSync(cfg, "utf8");
const next = text.replace(/ProbeEvents\s*=\s*(true|false)/i, "ProbeEvents = " + (want === "on" ? "true" : "false"));
if (next === text && !/ProbeEvents\s*=\s*(true|false)/i.test(text)) {
  console.error("la config no tiene ProbeEvents todavía; arranca el juego una vez");
  process.exit(1);
}
writeFileSync(cfg, next, "utf8");
const check = /ProbeEvents\s*=\s*(true|false)/i.exec(next);
console.log("ProbeEvents ahora = " + (check ? check[1] : "?"));
