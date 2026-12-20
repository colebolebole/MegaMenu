#!/usr/bin/env bash
# MegaMenu on Linux and Steam Deck. Works with the native Linux version of Megabonk and with Proton.
#   ./megamenu.sh           set up if needed, update the mod if the game changed, start the game
#   ./megamenu.sh update    only check for a game update and rebuild (add --force to rebuild anyway)
#   ./megamenu.sh remove    remove the mod
# Set MEGABONK_DIR if the game is not found, and YES=1 to skip the questions.
set -euo pipefail

APP=3405340
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
TOOLS=${MEGAMENU_TOOLS:-$HERE/.tools-linux}
STATE=${MEGAMENU_STATE:-$HERE/game-api-linux}
OUT=${MEGAMENU_OUT:-$HERE/bin-linux}
BEPINEX=https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP
BEPINEX_WIN_SHA=0db23e255f957d8c8e1eb5fa4c3a02487b14b9440eb2864abf30e9ec76ca1f60
SDK_URL=https://builds.dotnet.microsoft.com/dotnet/Sdk/8.0.428/dotnet-sdk-8.0.428-linux-x64.tar.gz
SDK_SHA=33212bb99a2bf003973d41106c7e8fe94208a12958ff601d4a476be379403c85a7dc9183a6ec64dfb44ded7102965be09f35add1758e68e9251bae7891d7b7bf
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

say() { printf '%s\n' "$@"; }
die() { printf 'Error: %s\n' "$*" >&2; exit 1; }
ask() {
    [ "${YES:-}" = 1 ] && return 0
    local answer=
    read -r -p "$1 [y/N] " answer || true
    [[ $answer == [yY]* ]] || die "Stopped. Nothing further was changed."
}
running() { command -v pgrep >/dev/null && pgrep -f 'Megabonk\.(x86_64|exe)' >/dev/null; }

steam_roots() {
    printf '%s\n' "$HOME/.local/share/Steam" "$HOME/.steam/root" "$HOME/.steam/steam" \
        "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam" "$HOME/snap/steam/common/.local/share/Steam"
}

find_game() {
    if [ -n "${MEGABONK_DIR:-}" ]; then printf '%s\n' "$MEGABONK_DIR"; return; fi
    local root library
    while read -r root; do
        [ -f "$root/steamapps/libraryfolders.vdf" ] || continue
        while read -r library; do
            if [ -d "$library/steamapps/common/Megabonk/Megabonk_Data" ]; then printf '%s\n' "$library/steamapps/common/Megabonk"; return; fi
        done < <(printf '%s\n' "$root"; sed -n 's/.*"path"[[:space:]]*"\(.*\)".*/\1/p' "$root/steamapps/libraryfolders.vdf")
    done < <(steam_roots)
}

start_game() {
    if command -v steam >/dev/null; then steam "steam://rungameid/$APP" >/dev/null 2>&1 &
    elif command -v flatpak >/dev/null && flatpak info com.valvesoftware.Steam >/dev/null 2>&1; then flatpak run com.valvesoftware.Steam "steam://rungameid/$APP" >/dev/null 2>&1 &
    elif command -v xdg-open >/dev/null; then xdg-open "steam://rungameid/$APP" >/dev/null 2>&1 &
    else die "Steam was not found. Start Megabonk yourself."; fi
}

unpack_zip() { # zip, folder
    if command -v unzip >/dev/null; then unzip -qo "$1" -d "$2"
    elif command -v bsdtar >/dev/null; then bsdtar -xf "$1" -C "$2"
    elif command -v python3 >/dev/null; then python3 -I -m zipfile -e "$1" "$2"
    else die "Install unzip first."; fi
}

setup_bepinex() {
    if [ "$KIND" = linux ]; then [ -f "$GAME/libdoorstop.so" ] && [ -f "$GAME/run_bepinex.sh" ] && return
    else [ -f "$GAME/winhttp.dll" ] && [ -d "$GAME/BepInEx/core" ] && return; fi
    local platform=linux zip
    [ "$KIND" = proton ] && platform=win
    zip="$TOOLS/bepinex-$platform.zip"
    if [ ! -f "$zip" ]; then
        ask "Download BepInEx, the mod loader (40 MB), from builds.bepinex.dev?"
        curl -fL --progress-bar -o "$zip.partial" "$BEPINEX-$platform-x64-6.0.0-be.794%2B54792c7.zip"
        mv "$zip.partial" "$zip"
    fi
    if [ "$KIND" = proton ]; then
        echo "$BEPINEX_WIN_SHA  $zip" | sha256sum -c --quiet - || { rm -f "$zip"; die "The BepInEx download is damaged. Run this again."; }
    fi
    say "Installing BepInEx..."
    unpack_zip "$zip" "$GAME"
    if [ "$KIND" = linux ]; then
        sed -i "s/^executable_name=.*/executable_name=\"$EXE\"/" "$GAME/run_bepinex.sh"
        chmod u+x "$GAME/run_bepinex.sh"
    fi
}

setup_sdk() {
    DOTNET=${MEGAMENU_DOTNET:-$TOOLS/dotnet/dotnet}
    if [ ! -f "$DOTNET" ]; then
        ask "Download the Microsoft .NET 8 SDK, the compiler (about 210 MB), from builds.dotnet.microsoft.com?"
        local archive="$TOOLS/dotnet-sdk.tar.gz"
        curl -fL --progress-bar -o "$archive" "$SDK_URL"
        echo "$SDK_SHA  $archive" | sha512sum -c --quiet - || { rm -f "$archive"; die "The .NET download is damaged. Run this again."; }
        mkdir -p "$TOOLS/dotnet"
        tar -xzf "$archive" -C "$TOOLS/dotnet"
        rm -f "$archive"
    fi
    CSC=$(ls -d "$(dirname "$DOTNET")"/sdk/*/Roslyn/bincore/csc.dll | tail -n 1)
}

# Steam only loads BepInEx on Linux if the game has a launch option. This looks for it in Steam's settings.
check_launch_option() {
    local want match root config
    if [ "$KIND" = linux ]; then want='./run_bepinex.sh %command%'; match=run_bepinex.sh
    else want='WINEDLLOVERRIDES="winhttp=n,b" %command%'; match=winhttp; fi
    while read -r root; do
        for config in "$root"/userdata/*/config/localconfig.vdf; do
            [ -f "$config" ] || continue
            awk -v id="\"$APP\"" '$1 == id { on = 1; depth = 0; next }
                on && /^[ \t]*\{/ { depth++ }
                on && /^[ \t]*\}/ { if (--depth <= 0) on = 0 }
                on && /"LaunchOptions"/ { print }' "$config" | grep -q "$match" && return
        done
    done < <(steam_roots)
    say "" "One step in Steam, needed only once:" \
        "  Right-click Megabonk > Properties > General > Launch Options, and enter:" "" "    $want" ""
    if [ "${YES:-}" != 1 ] && [ -t 0 ]; then read -r -p "Press Enter when that is done. " _ || true; fi
}

interop_hash() { cat "$GAME/BepInEx/interop/assembly-hash.txt" 2>/dev/null || true; }
state() { sed -n "s/^$1=//p" "$STATE/state.txt" 2>/dev/null || true; }

# BepInEx reads the game's code while the game starts, the first time and after each update.
generate_interop() {
    ask "Megabonk has to start once so BepInEx can read this version. Start it now?"
    local log="$GAME/BepInEx/LogOutput.log" waited=0
    rm -f "$log"
    start_game
    say "Waiting for BepInEx. This can take a few minutes..."
    until grep -qs 'Chainloader startup complete' "$log"; do
        sleep 1; waited=$((waited + 1))
        [ $waited -lt "${MEGAMENU_WAIT:-480}" ] || die "BepInEx did not start. Check the launch option above, and $log."
    done
    if running; then say "BepInEx is ready. Please close Megabonk to continue."; while running; do sleep 1; done; fi
}

# Clicking in the BepInEx console can freeze the game.
console_off() {
    local config="$GAME/BepInEx/config/BepInEx.cfg"
    [ -f "$config" ] && sed -i '/^\[Logging\.Console\]/,/^\[/ s/^Enabled = true/Enabled = false/' "$config" || true
}

compile() { # response file, options...; game runtime libraries are added
    local rsp=$1 f; shift
    {
        printf '%s\n' -nologo -nostdlib+ -langversion:latest -nowarn:CS1701,CS1702 "$@"
        for f in "$GAME"/dotnet/*.dll; do
            case ${f##*/} in
                *.Native.dll|*.Native.*.dll) ;;
                System.*|Microsoft.*|mscorlib.dll|netstandard.dll|WindowsBase.dll) printf -- '-r:"%s"\n' "$f" ;;
            esac
        done
    } > "$rsp"
    "$DOTNET" "$CSC" -noconfig "@$rsp"
}

scan() {
    cp "$GAME/BepInEx/core/Mono.Cecil.dll" "$OUT/"
    compile "$OUT/scanner.rsp" -target:exe "-out:\"$OUT/scanner.dll\"" "-r:\"$GAME/BepInEx/core/Mono.Cecil.dll\"" "\"$HERE/tools/Scanner.cs\"" || die "The scanner did not build."
    local code=0
    "$DOTNET" exec --runtimeconfig "$HERE/tools/scanner.runtimeconfig.json" "$OUT/scanner.dll" "$GAME/BepInEx/interop" "$HERE/src" \
        "$STATE/api.txt" "$STATE/api.new.txt" "$STATE/changes-$BUILD.md" "build $BUILD" || code=$?
    [ $code -ne 3 ] || die "This update removed something MegaMenu needs, so the mod was not rebuilt. It needs a code fix. See $STATE/changes-$BUILD.md"
    [ $code -eq 0 ] || die "The scan failed."
}

build_mod() {
    local args=(-target:library -optimize+ "-out:\"$OUT/MegaMenu.dll\"") f
    for f in 0Harmony BepInEx.Core BepInEx.Unity.IL2CPP BepInEx.Unity.Common Il2CppInterop.Runtime Il2CppInterop.Common; do args+=("-r:\"$GAME/BepInEx/core/$f.dll\""); done
    for f in "$GAME"/BepInEx/interop/*.dll; do args+=("-r:\"$f\""); done
    for f in "$HERE"/src/*.cs; do args+=("\"$f\""); done
    say "Building MegaMenu..."
    compile "$OUT/build.rsp" "${args[@]}" || die "MegaMenu does not build against this version of the game. $STATE/changes-$BUILD.md lists what changed, if this was an update."
    mkdir -p "$GAME/BepInEx/plugins/MegaMenu"
    cp "$OUT/MegaMenu.dll" "$GAME/BepInEx/plugins/MegaMenu/"
    say "Installed to $GAME/BepInEx/plugins/MegaMenu"
}

update() {
    local manifest="$GAME/../../appmanifest_$APP.acf" flags now
    BUILD=unknown
    if [ -f "$manifest" ]; then
        BUILD=$(sed -n 's/.*"buildid"[[:space:]]*"\([0-9]*\)".*/\1/p' "$manifest" | head -n 1)
        flags=$(sed -n 's/.*"StateFlags"[[:space:]]*"\([0-9]*\)".*/\1/p' "$manifest" | head -n 1)
        [ "$flags" = 4 ] || die "Steam is still updating Megabonk. Try again when it is done."
    fi
    now=$(cat "$GAME/$CODE" "$GAME/Megabonk_Data/il2cpp_data/Metadata/global-metadata.dat" | sha256sum | cut -d' ' -f1)
    if [ "$(state game)" = "$now" ] && [ -f "$GAME/BepInEx/plugins/MegaMenu/MegaMenu.dll" ] && [ "${1:-}" != --force ]; then
        say "Megabonk has not changed since the last check (build $BUILD)."
        return
    fi
    ! running || die "Megabonk is running. Close it and run this again."
    if [ -z "$(interop_hash)" ] || { [ -n "$(state game)" ] && [ "$(state game)" != "$now" ] && [ "$(state interop)" = "$(interop_hash)" ]; }; then
        generate_interop
    fi
    console_off
    scan
    build_mod
    # Recorded only once everything worked, so a failed update is tried again.
    mv "$STATE/api.new.txt" "$STATE/api.txt"
    printf 'game=%s\ninterop=%s\nbuild=%s\n' "$now" "$(interop_hash)" "$BUILD" > "$STATE/state.txt"
    say "MegaMenu is up to date with Megabonk build $BUILD."
}

command=${1:-run}
case $command in
    run|update|remove) ;;
    *) sed -n '2,6s/^# \{0,1\}//p' "${BASH_SOURCE[0]}"; exit 0 ;;
esac

GAME=$(find_game)
[ -n "$GAME" ] && [ -d "$GAME/Megabonk_Data" ] || die "Megabonk was not found. Set MEGABONK_DIR to its folder."
if [ -f "$GAME/GameAssembly.so" ]; then
    KIND=linux CODE=GameAssembly.so
    EXE=$(cd "$GAME" && ls -- *.x86_64 2>/dev/null | head -n 1)
    [ -n "$EXE" ] || die "The game's .x86_64 file was not found in $GAME"
elif [ -f "$GAME/GameAssembly.dll" ]; then KIND=proton CODE=GameAssembly.dll EXE=Megabonk.exe
else die "This does not look like Megabonk: $GAME"; fi
say "Game: $GAME ($KIND)"

if [ "$command" = remove ]; then
    ask "Remove MegaMenu? BepInEx and other mods stay."
    rm -rf "$GAME/BepInEx/plugins/MegaMenu"
    say "MegaMenu was removed."
    exit 0
fi

mkdir -p "$TOOLS" "$STATE" "$OUT"
setup_bepinex
setup_sdk
check_launch_option
update "${2:-}"
if [ "$command" = run ]; then say "Starting Megabonk. Press F1 in the game."; start_game; fi
