#!/bin/bash
LOG="C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/BepInEx/LogOutput.log"
wc -l < "$LOG" | tr -d ' ' > "$(dirname "$0")/.logbase"
echo "base=$(cat "$(dirname "$0")/.logbase")"
