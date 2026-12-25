#requires -version 5
# Instalador del mod Multijugador para art of rally (Windows).
# Lo lanza "Install.bat". No necesita permisos de administrador salvo que el juego
# esté instalado en una carpeta protegida.

param([switch]$Desinstalar)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch {}
$Host.UI.RawUI.WindowTitle = 'art of rally - Multijugador'

$Here    = Split-Path -Parent $MyInvocation.MyCommand.Path
$ModDll  = Join-Path $Here 'Multiplayer\ArtOfRallyMultiplayer.dll'
$BepSrc  = Join-Path $Here 'BepInEx-windows'
$AppId   = '550320'

function Titulo($t)  { Write-Host ''; Write-Host "  $t" -ForegroundColor Yellow; Write-Host ('  ' + ('-' * $t.Length)) -ForegroundColor DarkYellow }
function Paso($t)    { Write-Host "  > $t" -ForegroundColor Cyan }
function Bien($t)    { Write-Host "    OK  $t" -ForegroundColor Green }
function Aviso($t)   { Write-Host "    !!  $t" -ForegroundColor Yellow }
function Fallo($t)   { Write-Host ''; Write-Host "  ERROR: $t" -ForegroundColor Red }
function Fin($code)  { Write-Host ''; Read-Host '  Pulsa ENTER para cerrar' | Out-Null; exit $code }

function Buscar-Juego {
    $roots = New-Object System.Collections.Generic.List[string]
    foreach ($k in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
        try {
            $p = Get-ItemProperty -Path $k -ErrorAction Stop
            foreach ($v in @($p.SteamPath, $p.InstallPath)) { if ($v) { $roots.Add(($v -replace '/', '\')) } }
        } catch {}
    }
    $roots.Add("${env:ProgramFiles(x86)}\Steam"); $roots.Add("$env:ProgramFiles\Steam")
    $libs = New-Object System.Collections.Generic.List[string]
    foreach ($r in ($roots | Select-Object -Unique)) {
        if (-not (Test-Path $r)) { continue }
        $libs.Add($r)
        $vdf = Join-Path $r 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) {
            foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $libs.Add(($m.Groups[1].Value -replace '\\\\', '\'))
            }
        }
    }
    foreach ($l in ($libs | Select-Object -Unique)) {
        $name = 'artofrally'
        $acf = Join-Path $l "steamapps\appmanifest_$AppId.acf"
        if (Test-Path $acf) {
            $m = [regex]::Match((Get-Content $acf -Raw), '"installdir"\s+"([^"]+)"')
            if ($m.Success) { $name = $m.Groups[1].Value }
        }
        $dir = Join-Path $l "steamapps\common\$name"
        if (Test-Path (Join-Path $dir 'artofrally.exe')) { return $dir }
    }
    return $null
}

Clear-Host
Write-Host ''
Write-Host '   art of rally  ·  MULTIJUGADOR' -ForegroundColor White
Write-Host '   Carreras simultáneas con amigos de Steam' -ForegroundColor Gray

if (-not (Test-Path $ModDll)) { Fallo 'Falta Multiplayer\ArtOfRallyMultiplayer.dll. Descomprime el ZIP completo antes de instalar.'; Fin 1 }

Titulo '1. Comprobaciones'
Paso 'Buscando art of rally...'
if (Get-Process -Name 'artofrally' -ErrorAction SilentlyContinue) {
    Aviso 'El juego está abierto. Ciérralo para continuar.'
    while (Get-Process -Name 'artofrally' -ErrorAction SilentlyContinue) { Start-Sleep -Seconds 1 }
    Bien 'Juego cerrado.'
}
$Game = Buscar-Juego
if (-not $Game) {
    Aviso 'No he encontrado el juego automáticamente.'
    Write-Host '    En Steam: art of rally > Propiedades > Archivos instalados > Explorar,' -ForegroundColor Gray
    Write-Host '    copia la ruta de esa carpeta y pégala aquí.' -ForegroundColor Gray
    $Game = (Read-Host '    Carpeta del juego').Trim('"', ' ')
    if (-not (Test-Path (Join-Path $Game 'artofrally.exe'))) { Fallo "En '$Game' no está artofrally.exe."; Fin 1 }
}
Bien "Juego: $Game"

$Plugins = Join-Path $Game 'BepInEx\plugins'
$Target  = Join-Path $Plugins 'Multiplayer'
$Legacy  = Join-Path $Plugins 'Multijugador'   # nombre de la carpeta hasta la v0.11.0

if ($Desinstalar) {
    Titulo '2. Desinstalando'
    if ((Test-Path $Target) -or (Test-Path $Legacy)) {
        foreach ($d in $Target, $Legacy) { if (Test-Path $d) { Remove-Item $d -Recurse -Force } }
        Bien 'Mod eliminado.'
    } else { Aviso 'El mod no estaba instalado.' }
    Write-Host '    BepInEx se deja instalado (no molesta). Para quitarlo del todo, borra' -ForegroundColor Gray
    Write-Host '    winhttp.dll, doorstop_config.ini y la carpeta BepInEx de la carpeta del juego.' -ForegroundColor Gray
    Fin 0
}

try {
    Titulo '2. BepInEx (cargador de mods)'
    $hasBep = (Test-Path (Join-Path $Game 'winhttp.dll')) -and (Test-Path (Join-Path $Game 'BepInEx\core\BepInEx.dll'))
    if ($hasBep) {
        Bien 'BepInEx ya estaba instalado.'
    } else {
        Paso 'Instalando BepInEx 5.4.23.6...'
        Copy-Item -Path (Join-Path $BepSrc '*') -Destination $Game -Recurse -Force
        Bien 'BepInEx instalado.'
    }

    Titulo '3. Mod Multijugador'
    New-Item -ItemType Directory -Force -Path $Plugins | Out-Null
    # Versión antigua/experimental que choca con este mod
    $old = Join-Path $Plugins 'ParqueCerrado'
    if (Test-Path $old) {
        $bak = Join-Path $Game ('BepInEx\Respaldo-ParqueCerrado-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
        Move-Item $old $bak
        Aviso "Había otro mod de multijugador (ParqueCerrado). Lo he apartado a: $bak"
    }
    New-Item -ItemType Directory -Force -Path $Target | Out-Null
    Copy-Item $ModDll $Target -Force
    try { Get-ChildItem $Target -Recurse | Unblock-File -ErrorAction SilentlyContinue } catch {}
    try { Get-ChildItem (Join-Path $Game 'BepInEx') -Recurse -Filter *.dll | Unblock-File -ErrorAction SilentlyContinue } catch {}
    $a = (Get-FileHash $ModDll -Algorithm SHA256).Hash
    $b = (Get-FileHash (Join-Path $Target 'ArtOfRallyMultiplayer.dll') -Algorithm SHA256).Hash
    if ($a -ne $b) { throw 'La copia del mod no coincide con el original.' }
    Bien "Mod copiado en $Target"
} catch {
    Fallo $_.Exception.Message
    Write-Host '    Si la carpeta del juego está protegida, haz clic derecho en Install.bat' -ForegroundColor Gray
    Write-Host '    y elige "Ejecutar como administrador".' -ForegroundColor Gray
    Fin 1
}

Titulo '¡Listo!'
Write-Host '    1. Abre art of rally desde Steam (el primer arranque con mods tarda un poco más).' -ForegroundColor White
Write-Host '    2. En el menú principal verás la opción "multijugador".' -ForegroundColor White
Write-Host '    3. Crea una sala e invita a tus amigos, o únete con el código que te pasen.' -ForegroundColor White
Write-Host ''
Write-Host '    Todos los pilotos necesitáis esta misma versión del mod.' -ForegroundColor Gray
Write-Host '    Si algo falla, envía el archivo:' -ForegroundColor Gray
Write-Host "    $Game\BepInEx\LogOutput.log" -ForegroundColor Gray
Fin 0
