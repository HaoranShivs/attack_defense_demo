#!/usr/bin/env bash
set -euo pipefail
task_script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
task_windows_script="$(wslpath -w "$task_script_dir/Invoke-Unity.ps1")"
exec powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$task_windows_script" "$@"
