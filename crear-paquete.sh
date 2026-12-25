#!/usr/bin/env bash
# Compila el mod y genera el ZIP para repartir: dist/art_of_rally_Mod-Multiplayer-vX.Y.Z.zip
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' ArtOfRallyMultijugador.csproj)"
nix develop "path:." -c dotnet build -c Release "$@"

mkdir -p paquete/archivos/Multijugador dist
cp bin/Release/ArtOfRallyMultijugador.dll paquete/archivos/Multijugador/

NAME="art_of_rally_Mod-Multiplayer-v$VERSION"
rm -rf "dist/$NAME" "dist/$NAME.zip"
cp -r paquete "dist/$NAME"
chmod +x "dist/$NAME/instalar-linux.sh" "dist/$NAME/archivos/BepInEx-linux/run_bepinex.sh"
(cd dist && nix shell nixpkgs#zip -c zip -qr -X "$NAME.zip" "$NAME")
rm -rf "dist/$NAME"
echo "Paquete creado: $(pwd)/dist/$NAME.zip"
