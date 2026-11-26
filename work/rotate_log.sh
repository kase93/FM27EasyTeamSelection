#!/bin/bash
# Aparta el log actual para que el arranque cree uno limpio (y las esperas no casen con el anterior).
LOG="C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/BepInEx/LogOutput.log"
if [ -f "$LOG" ]; then mv -f "$LOG" "$LOG.prev"; fi
echo "log rotado"
