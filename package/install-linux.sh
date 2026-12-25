#!/usr/bin/env bash
# Instalador del mod Multijugador para art of rally (Linux: nativo o Proton).
# Uso:  bash install-linux.sh [--nativo|--proton] [--juego RUTA] [--desinstalar]
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
FILES="$HERE/files"
DLL="$FILES/Multiplayer/ArtOfRallyMultiplayer.dll"
APPID=550320

if [ -t 1 ]; then Y=$'\e[33m'; C=$'\e[36m'; G=$'\e[32m'; R=$'\e[31m'; D=$'\e[90m'; B=$'\e[1m'; N=$'\e[0m'; else Y= C= G= R= D= B= N=; fi
titulo() { echo; echo "  ${Y}${B}$1${N}"; }
paso()   { echo "  ${C}>${N} $1"; }
bien()   { echo "    ${G}OK${N}  $1"; }
aviso()  { echo "    ${Y}!!${N}  $1"; }
fallo()  { echo; echo "  ${R}ERROR:${N} $1"; exit 1; }

MODE=""; GAME=""; UNINSTALL=0
while [ $# -gt 0 ]; do
  case "$1" in
    --nativo) MODE=nativo ;;
    --proton) MODE=proton ;;
    --juego) GAME="${2:-}"; shift ;;
    --desinstalar) UNINSTALL=1 ;;
    *) fallo "Opción desconocida: $1" ;;
  esac
  shift
done

echo
echo "   ${B}art of rally  ·  MULTIJUGADOR${N}"
echo "   ${D}Carreras simultáneas con amigos de Steam${N}"

[ -f "$DLL" ] || fallo "Falta files/Multiplayer/ArtOfRallyMultiplayer.dll. Descomprime el ZIP completo."

titulo "1. Comprobaciones"
if pgrep -x artofrally.x64 >/dev/null 2>&1 || pgrep -f 'artofrally\.exe' >/dev/null 2>&1; then
  aviso "El juego está abierto. Ciérralo para continuar..."
  while pgrep -x artofrally.x64 >/dev/null 2>&1 || pgrep -f 'artofrally\.exe' >/dev/null 2>&1; do sleep 1; done
  bien "Juego cerrado."
fi

paso "Buscando art of rally..."
if [ -z "$GAME" ]; then
  roots=("$HOME/.local/share/Steam" "$HOME/.steam/steam" "$HOME/.steam/root"
         "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam" "$HOME/snap/steam/common/.local/share/Steam")
  libs=()
  for r in "${roots[@]}"; do
    [ -d "$r/steamapps" ] || continue
    libs+=("$r")
    vdf="$r/steamapps/libraryfolders.vdf"
    if [ -f "$vdf" ]; then
      while IFS= read -r p; do libs+=("$p"); done < <(sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"/\1/p' "$vdf")
    fi
  done
  for l in "${libs[@]}"; do
    name=artofrally
    acf="$l/steamapps/appmanifest_$APPID.acf"
    [ -f "$acf" ] && name="$(sed -n 's/^[[:space:]]*"installdir"[[:space:]]*"\(.*\)"/\1/p' "$acf" | head -1)"
    d="$l/steamapps/common/${name:-artofrally}"
    if [ -d "$d/artofrally_Data" ]; then GAME="$(cd "$d" && pwd -P)"; break; fi
  done
fi
if [ -z "$GAME" ] || [ ! -d "$GAME/artofrally_Data" ]; then
  aviso "No he encontrado el juego. En Steam: Propiedades > Archivos instalados > Explorar."
  read -r -p "    Pega aquí la ruta de la carpeta del juego: " GAME
  GAME="${GAME%\"}"; GAME="${GAME#\"}"
  [ -d "$GAME/artofrally_Data" ] || fallo "En '$GAME' no está art of rally."
fi
bien "Juego: $GAME"

PLUGINS="$GAME/BepInEx/plugins"
TARGET="$PLUGINS/Multiplayer"
LEGACY="$PLUGINS/Multijugador"   # nombre de la carpeta hasta la v0.11.0

if [ "$UNINSTALL" = 1 ]; then
  titulo "2. Desinstalando"
  if [ -d "$TARGET" ] || [ -d "$LEGACY" ]; then rm -rf "$TARGET" "$LEGACY"; bien "Mod eliminado."; else aviso "El mod no estaba instalado."; fi
  exit 0
fi

if [ -z "$MODE" ]; then
  native=0; proton=0
  [ -f "$GAME/artofrally.x64" ] && native=1
  [ -f "$GAME/artofrally.exe" ] && proton=1
  if [ $native = 1 ] && [ $proton = 1 ]; then
    aviso "Están los ejecutables de Linux y de Windows."
    read -r -p "    ¿Usas Proton en Steam para este juego? [s/N] " ans
    case "$ans" in s|S|si|sí|y|Y) MODE=proton ;; *) MODE=nativo ;; esac
  elif [ $proton = 1 ]; then MODE=proton
  elif [ $native = 1 ]; then MODE=nativo
  else fallo "No encuentro el ejecutable del juego."
  fi
fi
bien "Modo: $MODE"

titulo "2. BepInEx (cargador de mods)"
if [ "$MODE" = nativo ]; then
  if [ -f "$GAME/run_bepinex.sh" ] && [ -f "$GAME/BepInEx/core/BepInEx.dll" ] && [ -f "$GAME/libdoorstop.so" ]; then
    bien "BepInEx (Linux) ya estaba instalado."
    if grep -q '^executable_name=""' "$GAME/run_bepinex.sh"; then
      sed -i 's/^executable_name=""/executable_name="artofrally.x64"/' "$GAME/run_bepinex.sh"
      bien "run_bepinex.sh configurado para artofrally.x64."
    fi
  else
    paso "Instalando BepInEx 5.4.23.6 (Linux)..."
    cp -r "$FILES/BepInEx-linux/." "$GAME/"
    bien "BepInEx instalado."
  fi
  chmod u+x "$GAME/run_bepinex.sh"
  LAUNCH='./run_bepinex.sh %command%'
else
  if [ -f "$GAME/winhttp.dll" ] && [ -f "$GAME/BepInEx/core/BepInEx.dll" ]; then
    bien "BepInEx (Windows/Proton) ya estaba instalado."
  else
    paso "Instalando BepInEx 5.4.23.6 (Windows, para Proton)..."
    cp -r "$FILES/BepInEx-windows/." "$GAME/"
    bien "BepInEx instalado."
  fi
  LAUNCH='WINEDLLOVERRIDES="winhttp=n,b" %command%'
fi

titulo "3. Mod Multijugador"
mkdir -p "$PLUGINS"
if [ -d "$PLUGINS/ParqueCerrado" ]; then
  bak="$GAME/BepInEx/Respaldo-ParqueCerrado-$(date +%Y%m%d-%H%M%S)"
  mv "$PLUGINS/ParqueCerrado" "$bak"
  aviso "Había otro mod de multijugador (ParqueCerrado). Lo he apartado a: $bak"
fi
if [ -d "$LEGACY" ]; then rm -rf "$LEGACY"; bien "Versión anterior del mod eliminada."; fi
mkdir -p "$TARGET"
cp -f "$DLL" "$TARGET/"
cmp -s "$DLL" "$TARGET/ArtOfRallyMultiplayer.dll" || fallo "La copia del mod no coincide con el original."
bien "Mod copiado en $TARGET"

titulo "4. Opciones de lanzamiento de Steam"
configured=0
for cfg in "$HOME"/.local/share/Steam/userdata/*/config/localconfig.vdf "$HOME"/.steam/steam/userdata/*/config/localconfig.vdf; do
  [ -f "$cfg" ] || continue
  if [ "$MODE" = nativo ] && grep -q 'run_bepinex.sh' "$cfg"; then configured=1; fi
  if [ "$MODE" = proton ] && grep -q 'winhttp' "$cfg"; then configured=1; fi
done
if [ $configured = 1 ]; then
  bien "Parece que ya las tienes puestas."
else
  aviso "Hay que hacer esto UNA vez a mano (Steam no deja hacerlo desde fuera):"
fi
echo "    En Steam: art of rally > Propiedades > General > Opciones de lanzamiento:"
echo
echo "        ${B}${LAUNCH}${N}"
echo

titulo "¡Listo!"
echo "    1. Abre art of rally desde Steam (el primer arranque con mods tarda algo más)."
echo "    2. En el menú principal verás la opción \"multijugador\"."
echo "    3. Crea una sala e invita a tus amigos, o únete con el código que te pasen."
echo
echo "    ${D}Todos los pilotos necesitáis la misma versión del mod."
echo "    Si algo falla, envía: $GAME/BepInEx/LogOutput.log${N}"
