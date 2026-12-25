#!/bin/bash
source "$port/compat/portlibs.sh" || exit 4
error=
if ! portlibs_select "$port" "$port/ua_host" "$(portcompat_arm32_libdirs)" >"$port/reports/dependencias.log" 2>&1; then
    error="REVISA REPORTS DEPENDENCIAS LOG"
fi
if [[ -n $error ]]; then
    printf '0\nFIRMWARE SIN LAS DEPENDENCIAS NECESARIAS\n%s\n-1\n' "$error" > "$port/reports/preflight.status"
    "$port/console-preparer/progress" "$port/reports/preflight.status" 0 'IRON MEAT' || true
    exit 4
fi
