#!/usr/bin/env bash
# Compila el mod y genera el ZIP para repartir: dist/art_of_rally_Mod-Multiplayer-vX.Y.Z.zip
#
# BepInEx no está en el repositorio: se descarga de su página oficial (versión fija, comprobada
# con SHA-256) y se guarda en dist/bepinex-<versión>/ para no descargarlo cada vez.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' ArtOfRallyMultiplayer.csproj)"

BEPINEX=5.4.23.6
BEPINEX_URL="https://github.com/BepInEx/BepInEx/releases/download/v$BEPINEX"
BEPINEX_LINUX="BepInEx_linux_x64_$BEPINEX.zip"
BEPINEX_LINUX_SHA256=f8ac87a97fb1ef85451c04ace1fddb7dd7eb0b079c179b989d6bc462c98bd365
BEPINEX_WINDOWS="BepInEx_win_x64_$BEPINEX.zip"
BEPINEX_WINDOWS_SHA256=6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755
BEPINEX_LICENSE_URL="https://raw.githubusercontent.com/BepInEx/BepInEx/v$BEPINEX/LICENSE"
BEPINEX_LICENSE_SHA256=e6e534ef6f4347b6449407ee046a3d09cb0174c6f688c996ad0bed94b74b3933

tools() { nix shell nixpkgs#zip nixpkgs#unzip -c "$@"; }

# fetch URL FICHERO SHA256: descarga (si no está ya) y comprueba la firma.
fetch() {
  local url="$1" file="$2" sha="$3"
  if [ ! -f "$file" ] || ! echo "$sha  $file" | sha256sum -c --quiet - 2>/dev/null; then
    echo "Descargando $(basename "$file")..."
    curl -fsSL -o "$file.part" "$url"
    mv "$file.part" "$file"
  fi
  echo "$sha  $file" | sha256sum -c --quiet - || { echo "La firma de $file no coincide." >&2; exit 1; }
}

nix develop "path:." -c dotnet build -c Release "$@"

CACHE="dist/bepinex-$BEPINEX"
mkdir -p "$CACHE"
fetch "$BEPINEX_URL/$BEPINEX_LINUX" "$CACHE/$BEPINEX_LINUX" "$BEPINEX_LINUX_SHA256"
fetch "$BEPINEX_URL/$BEPINEX_WINDOWS" "$CACHE/$BEPINEX_WINDOWS" "$BEPINEX_WINDOWS_SHA256"
fetch "$BEPINEX_LICENSE_URL" "$CACHE/LICENSE" "$BEPINEX_LICENSE_SHA256"

NAME="art_of_rally_Mod-Multiplayer-v$VERSION"
STAGE="dist/$NAME"
rm -rf "$STAGE" "dist/$NAME.zip"
cp -r package "$STAGE"
mkdir -p "$STAGE/files/Multiplayer"
cp bin/Release/ArtOfRallyMultiplayer.dll "$STAGE/files/Multiplayer/"
tools unzip -q "$CACHE/$BEPINEX_LINUX" -d "$STAGE/files/BepInEx-linux"
tools unzip -q "$CACHE/$BEPINEX_WINDOWS" -d "$STAGE/files/BepInEx-windows"
cp "$CACHE/LICENSE" "$STAGE/files/LICENSE-BepInEx.txt"
# En Linux nativo, run_bepinex.sh tiene que saber qué ejecutable lanzar.
sed -i 's/^executable_name=""/executable_name="artofrally.x64"/' "$STAGE/files/BepInEx-linux/run_bepinex.sh"
chmod +x "$STAGE/install-linux.sh" "$STAGE/files/BepInEx-linux/run_bepinex.sh"
(cd dist && tools zip -qr -X "$NAME.zip" "$NAME")
rm -rf "$STAGE"
echo "Package created: $(pwd)/dist/$NAME.zip"
