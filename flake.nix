{
  description = "art of rally - mod multijugador (BepInEx)";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";

  outputs = { nixpkgs, ... }:
    let
      forAll = f: nixpkgs.lib.genAttrs [ "x86_64-linux" "aarch64-linux" ]
        (system: f nixpkgs.legacyPackages.${system});
    in {
      devShells = forAll (pkgs: {
        default = pkgs.mkShell {
          packages = [ pkgs.dotnet-sdk_8 pkgs.gh ];
          DOTNET_CLI_TELEMETRY_OPTOUT = "1";
        };
      });
    };
}
