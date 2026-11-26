#!/usr/bin/env node
// Copia el plugin compilado al juego y verifica el hash. Falla claro si el juego está abierto.
// Uso: node tools/deploy_plugin.mjs
import { copyFileSync, existsSync, statSync } from "node:fs";
import { execSync } from "node:child_process";
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const GAME = process.env.FM27_DIR ?? "C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27";
// Rutas relativas al propio repo (nada fuera del proyecto).
const REPO = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const SRC_DIR = resolve(REPO, "plugin/ProjectFM.Plugin/bin/Release");
const DST_DIR = GAME + "/BepInEx/plugins";

const files = ["ProjectFM.Plugin.dll"];

function running() {
  try {
    const out = execSync('tasklist /FI "IMAGENAME eq fm.exe" /NH', { encoding: "utf8" });
    return /fm\.exe/i.test(out);
  } catch {
    return false;
  }
}

function sha(p) {
  return createHash("sha256").update(readFileSync(p)).digest("hex");
}

if (running()) {
  console.error("✗ FM27 está abierto: cierra el juego y vuelve a lanzar este script.");
  process.exit(1);
}

for (const f of files) {
  const src = `${SRC_DIR}/${f}`;
  if (!existsSync(src)) {
    console.error(`✗ no existe ${src} (compila primero: dotnet build plugin/ProjectFM.Plugin -c Release)`);
    process.exit(1);
  }
  const dst = `${DST_DIR}/${f}`;
  copyFileSync(src, dst);
  const a = sha(src);
  const b = sha(dst);
  if (a !== b) {
    console.error(`✗ hash distinto en ${f}`);
    process.exit(1);
  }
  console.log(`✓ ${f}  ${a.slice(0, 12)}…  ${(statSync(dst).size / 1024).toFixed(0)} KB`);
}

console.log("\nDesplegado y verificado. Ya puedes arrancar FM27.");
