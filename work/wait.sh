#!/bin/bash
# Uso: work/wait.sh <patron> [segundos]
# Asume que el log se ha rotado antes de arrancar (work/rotate_log.sh), así que busca en todo el fichero.
LOG="C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/BepInEx/LogOutput.log"
pattern="$1"; limit="${2:-120}"; i=0
while [ $i -lt "$limit" ]; do
  if [ -f "$LOG" ] && grep -q "$pattern" "$LOG" 2>/dev/null; then echo "ok tras ${i}s: $pattern"; exit 0; fi
  sleep 1; i=$((i+1))
done
echo "TIMEOUT: $pattern"; exit 1
