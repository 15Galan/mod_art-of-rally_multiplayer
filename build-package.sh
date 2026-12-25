#!/usr/bin/env bash
# Compila el mod y genera el ZIP para repartir: dist/art_of_rally_Mod-Multiplayer-vX.Y.Z.zip
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' ArtOfRallyMultiplayer.csproj)"
nix develop "path:." -c dotnet build -c Release "$@"

mkdir -p package/files/Multiplayer dist
cp bin/Release/ArtOfRallyMultiplayer.dll package/files/Multiplayer/

NAME="art_of_rally_Mod-Multiplayer-v$VERSION"
rm -rf "dist/$NAME" "dist/$NAME.zip"
cp -r package "dist/$NAME"
chmod +x "dist/$NAME/install-linux.sh" "dist/$NAME/files/BepInEx-linux/run_bepinex.sh"
(cd dist && nix shell nixpkgs#zip -c zip -qr -X "$NAME.zip" "$NAME")
rm -rf "dist/$NAME"
echo "Package created: $(pwd)/dist/$NAME.zip"
