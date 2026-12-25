#!/bin/bash
set -euo pipefail
port=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd -P)
cd -- "$port"
mkdir -p reports saves
exec 9>"/tmp/portlandia-session-${port##*/}.lock"
if command -v flock >/dev/null 2>&1; then flock -n 9 2>/dev/null || exit 0; fi
exec > reports/ports.log 2>&1
[[ $(uname -m) == aarch64 ]] || { echo 'Este adaptador requiere Linux AArch64.'; exit 4; }
source "$port/compat/portcompat.sh"
if [[ -r $port/compat/memory-session.sh ]]; then source "$port/compat/memory-session.sh"; fi
portcompat_detect
portcompat_load_control Y
portcompat_controls /opt/inttools/gamecontrollerdb.txt
portcompat_apply_backends
firmware_graphics_dir=
restore=0
child=
guard_pid=
prefetch_pid=
cleanup() {
    local rc=$?
    trap - EXIT HUP INT TERM
    if [[ -n $guard_pid ]]; then kill -TERM "$guard_pid" 2>/dev/null || true; wait "$guard_pid" 2>/dev/null || true; fi
    if [[ -n $child ]]; then kill -TERM "$child" 2>/dev/null || true; wait "$child" 2>/dev/null || true; fi
    if [[ -n $prefetch_pid ]]; then kill -TERM "$prefetch_pid" 2>/dev/null || true; wait "$prefetch_pid" 2>/dev/null || true; fi
    if command -v python3 >/dev/null && [[ -r $port/port_clocks.py ]]; then
        (portcompat_priv python3 "$port/port_clocks.py" restore || python3 "$port/port_clocks.py" restore) || true
    fi
    if declare -F portcompat_memory_stop >/dev/null 2>&1; then
        portcompat_memory_stop || true
    fi
    if [[ $firmware_graphics_dir == /tmp/portlandia-graphics.* ]]; then
        rm -f -- "$firmware_graphics_dir/libEGL.so.1" "$firmware_graphics_dir/libGLESv2.so.2" \
            "$firmware_graphics_dir/libgbm.so.1" "$firmware_graphics_dir/libMali.so"
        rmdir -- "$firmware_graphics_dir" || true
    fi
    portcompat_finish
    [[ $restore != 1 ]] || portcompat_priv systemctl start emulationstation.service || true
    exit "$rc"
}
trap cleanup EXIT
trap 'exit 143' INT TERM HUP
if [[ ${PORTLANDIA_STOP_ES:-auto} != 0 ]] && portcompat_is_r36_validated &&
   command -v systemctl >/dev/null 2>&1 && systemctl is-active --quiet emulationstation.service 2>/dev/null; then
    portcompat_priv systemctl stop emulationstation.service && restore=1 || true
fi
ironmeat_egl_driver=${SDL_VIDEO_EGL_DRIVER:-}
ironmeat_gl_driver=${SDL_VIDEO_GL_DRIVER:-}
unset LD_PRELOAD LD_LIBRARY_PATH PYTHONHOME PYTHONPATH
if [[ -r $port/compat/native-graphics.sh ]]; then source "$port/compat/native-graphics.sh"; fi
if [[ -r $port/preflight.sh ]]; then source "$port/preflight.sh"; fi
export PYTHONDONTWRITEBYTECODE=1 PYTHONUNBUFFERED=1
[[ ! -r /etc/ssl/certs/ca-certificates.crt ]] || export SSL_CERT_FILE=/etc/ssl/certs/ca-certificates.crt
python="$port/console-preparer/python/bin/python3.12"
loader="$port/runtime/ld-linux-aarch64.so.1"
run_python() {
    PYTHONHOME="$port/console-preparer/python" PYTHONPATH="$port:$port/console-preparer/python/lib/python3.12/site-packages" \
        "$loader" --library-path "$port/console-preparer/python/lib:$port/runtime/lib" "$python" -B -s "$port/preparar.py" --root "$port" "$@"
}
# The preparer uses its own CPU userspace. The game keeps firmware SDL/graphics.
if ! run_python --check; then
    status="$port/reports/install.status"
    export DANI_PREP_STATUS="$status"
    printf '1\nCOMPROBANDO ARCHIVOS ORIGINALES\nSELECT Y START PARA CANCELAR\n0\n' > "$status"
    sha256sum -c preparador.sha256 >/dev/null || exit 4
    PYTHONHOME="$port/console-preparer/python" PYTHONPATH="$port:$port/console-preparer/python/lib/python3.12/site-packages" \
        "$loader" --library-path "$port/console-preparer/python/lib:$port/runtime/lib" "$python" -B -s "$port/preparar.py" --root "$port" \
        > "$port/reports/instalacion.log" 2>&1 &
    child=$!
    if ! "$port/console-preparer/progress" "$status" "$child" 'Iron Meat'; then
        kill -TERM "$child" 2>/dev/null || true
        wait "$child" || true
        child=
        exit 2
    fi
    wait "$child" || { child=; exit 2; }
    child=
    run_python --check || exit 4
fi
unset PYTHONHOME PYTHONPATH DANI_PREP_STATUS
ulimit -c 0
arm_libs=$(portcompat_arm32_libdirs)
export UA_DISPLAY=sdl UA_SDK_INT=22 UA_FPS=1
export UA_FRAME_RATE=${UA_FRAME_RATE:-60}
export UA_SWAP_INTERVAL=${UA_SWAP_INTERVAL:-0}
export UA_GL_MEMO=${UA_GL_MEMO:-0}
export UA_GL_DSCLEAR=${UA_GL_DSCLEAR:-0}
export UA_GL_FBO_INVAL=${UA_GL_FBO_INVAL:-1}
export UA_AFFINITY=${UA_AFFINITY:-'UnityMain:3 UnityGfxDeviceW:2 FMOD*:1 *:0-1'}
export UA_PAD_NAME='Xbox 360 Controller'
export UA_KEEP_LOGS=${UA_KEEP_LOGS:-0}
if [[ ${IRONMEAT_ASPECT_FORCE:-0} != 1 && -z ${IRONMEAT_ASPECT:-} ]]; then
    if [[ -n ${PORTLANDIA_PHYSICAL_W:-} && -n ${PORTLANDIA_PHYSICAL_H:-} ]] &&
       (( PORTLANDIA_PHYSICAL_W > 0 && PORTLANDIA_PHYSICAL_H > 0 )); then
        if (( PORTLANDIA_PHYSICAL_W * 100 <= PORTLANDIA_PHYSICAL_H * 112 )); then
            export IRONMEAT_ASPECT=1:1
        elif (( PORTLANDIA_PHYSICAL_W * 100 >= PORTLANDIA_PHYSICAL_H * 155 )); then
            export IRONMEAT_ASPECT=16:9
        else
            export IRONMEAT_ASPECT=4:3
        fi
    fi
fi
export IRONMEAT_ASPECT=${IRONMEAT_ASPECT:-4:3}
export IRONMEAT_CRT=${IRONMEAT_CRT:-0}
export IRONMEAT_PERF_DIAG=0
export SDL_GAMECONTROLLER_USE_BUTTON_LABELS=0
export XDG_CONFIG_HOME="$port/saves/config"
export UA_STATE_DIR="$port/saves/state"
unset UA_KEYMAP UA_RENDER_SCALE UA_RENDER_SIZE UA_INPUT_SCRIPT
if [[ $(uname -r) == 4.4.* && -z ${ANDROID_SLES_OUTPUT:-} ]] && command -v aplay >/dev/null && command -v python3 >/dev/null; then
    export ANDROID_SLES_OUTPUT=pipe
    export ANDROID_SLES_PIPE_CMD='python3 -I -S ../tools/pace_pcm.py | { aplay -q -t raw -f S16_LE -r 48000 -c 2 --buffer-time=52000 --period-time=10667 - || exec aplay -q -D plughw:0,0 -t raw -f S16_LE -r 48000 -c 2 --buffer-time=52000 --period-time=10667 -; }'
fi
if declare -F portcompat_memory_start >/dev/null 2>&1; then
    portcompat_memory_start || true
fi
if command -v python3 >/dev/null && [[ -r $port/port_clocks.py ]]; then
    (portcompat_priv python3 "$port/port_clocks.py" start || python3 "$port/port_clocks.py" start) || true
fi
source "$port/compat/portlibs.sh" || exit 4
portlibs_select "$port" "$port/ua_host" "$port/game/lib${arm_libs:+:$arm_libs}" || exit 4
portcompat_before_exec "$port/ua_host" || true
cd -- "$port/game"
if [[ -n $firmware_graphics_dir ]]; then
    if [[ -n $ironmeat_egl_driver ]]; then export SDL_VIDEO_EGL_DRIVER="$ironmeat_egl_driver"; else unset SDL_VIDEO_EGL_DRIVER; fi
    if [[ -n $ironmeat_gl_driver ]]; then export SDL_VIDEO_GL_DRIVER="$ironmeat_gl_driver"; else unset SDL_VIDEO_GL_DRIVER; fi
fi
HOME="$port/saves" LD_LIBRARY_PATH="$port/game/lib${arm_libs:+:$arm_libs}" "${PORTLIBS_RUN[@]}" "$port/game" 9>&- &
child=$!
printf '200\n' >"/proc/$child/oom_score_adj" 2>/dev/null || true
if command -v python3 >/dev/null && [[ -r $port/port_clocks.py ]]; then
    (portcompat_priv python3 "$port/port_clocks.py" guard "$child" || python3 "$port/port_clocks.py" guard "$child") &
    guard_pid=$!
fi
result=0
wait "$child" || result=$?
child=
printf 'IRONMEAT_EXIT=%s\n' "$result"
exit "$result"
