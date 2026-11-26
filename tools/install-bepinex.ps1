<#
.SYNOPSIS
    Instala BepInEx 6 (IL2CPP) en Football Manager 27 y prepara plugin/lib para compilar.

.DESCRIPTION
    Por defecto SOLO MUESTRA lo que haria (dry-run). Para ejecutar de verdad:

        # 1) instalar en el juego (requiere PowerShell como Administrador)
        .\install-bepinex.ps1 -Apply

        # 2) arrancar FM27 una vez hasta el menu y cerrarlo
        #    (genera BepInEx\interop\*.dll y BepInEx\LogOutput.log)

        # 3) copiar las DLL al repo para poder compilar el plugin
        .\install-bepinex.ps1 -SyncLib

    No toca ningun fichero del juego: BepInEx se instala al lado (winhttp.dll,
    doorstop_config.ini, BepInEx\, dotnet\). Si ya existe winhttp.dll, avisa y no
    escribe nada.

.PARAMETER GameDir
    Carpeta del juego. Por defecto la ruta de Steam de FM27.

.PARAMETER Zip
    Zip de BepInEx. Por defecto el que hay junto a este script.

.PARAMETER Apply
    Extrae BepInEx en GameDir (necesita Administrador).

.PARAMETER SyncLib
    Copia BepInEx\core\*.dll + BepInEx\interop\*.dll a plugin\lib\ para compilar.

.PARAMETER Build
    Compila plugin\ProjectFM.Plugin y lo despliega en <juego>\BepInEx\plugins.
    Requiere haber ejecutado -SyncLib antes.

.PARAMETER Force
    Permite sobrescribir un winhttp.dll ya existente (solo con -Apply).
#>
[CmdletBinding()]
param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27",
    [string]$Zip,
    [switch]$Apply,
    [switch]$SyncLib,
    [switch]$Build,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path -Parent $PSScriptRoot          # ...\ProjectFM
$LibDir   = Join-Path $RepoRoot 'plugin\lib'
$BepInExZipDir = Join-Path $PSScriptRoot 'bepinex'

if (-not $Zip) {
    $candidate = Get-ChildItem -Path $BepInExZipDir -Filter 'BepInEx-Unity.IL2CPP-win-x64-*.zip' -ErrorAction SilentlyContinue |
                 Sort-Object Name -Descending | Select-Object -First 1
    if (-not $candidate) { throw "No encuentro el zip de BepInEx en $BepInExZipDir" }
    $Zip = $candidate.FullName
}

function Write-Step([string]$text) { Write-Host "  - $text" }
function Write-Head([string]$text) { Write-Host ""; Write-Host $text -ForegroundColor Cyan }

# ---------------------------------------------------------------- comprobaciones

Write-Head "Comprobando entorno"

if (-not (Test-Path $Zip)) { throw "No existe el zip: $Zip" }
$zipInfo = Get-Item $Zip
Write-Step ("zip      : {0} ({1:N1} MB)" -f $zipInfo.Name, ($zipInfo.Length / 1MB))

$fmExe  = Join-Path $GameDir 'fm.exe'
$gameAs = Join-Path $GameDir 'GameAssembly.dll'
if (-not (Test-Path $fmExe)) {
    throw "No parece la carpeta de FM27 (falta fm.exe): $GameDir`nUsa -GameDir ""<ruta del juego>""."
}
Write-Step ("juego    : {0}" -f $GameDir)

if (Test-Path $gameAs) {
    $asm = Get-Item $gameAs
    Write-Step ("binario  : GameAssembly.dll {0:N0} bytes" -f $asm.Length)
} else {
    Write-Warning "No existe GameAssembly.dll en $GameDir (instalacion incompleta?)"
}

$winhttp = Join-Path $GameDir 'winhttp.dll'
$bepinexDir = Join-Path $GameDir 'BepInEx'
$alreadyInstalled = (Test-Path $bepinexDir) -and (Test-Path $winhttp)
if ($alreadyInstalled) {
    $verFile = Join-Path $bepinexDir 'projectfm-bepinex-version.txt'
    $ver = if (Test-Path $verFile) { (Get-Content $verFile -Raw).Trim() } else { 'desconocida' }
    Write-Step ("estado   : BepInEx ya presente (version {0})" -f $ver)
} elseif (Test-Path $winhttp) {
    Write-Step "estado   : hay un winhttp.dll que NO es de esta instalacion (otro loader?)"
} else {
    Write-Step "estado   : BepInEx no instalado"
}

$libCoreCount = 0
$libInteropCount = 0
if (Test-Path (Join-Path $LibDir '')) {
    $libCoreCount = @(Get-ChildItem -Path $LibDir -Filter '*.dll' -File -ErrorAction SilentlyContinue).Count
    $libInteropPath = Join-Path $LibDir 'interop'
    if (Test-Path $libInteropPath) {
        $libInteropCount = @(Get-ChildItem -Path $libInteropPath -Filter '*.dll' -File -ErrorAction SilentlyContinue).Count
    }
}
Write-Step ("plugin/lib: {0} DLL en lib, {1} en lib\interop" -f $libCoreCount, $libInteropCount)

# ---------------------------------------------------------------- modo -Apply

if ($Apply) {
    Write-Head "Instalando BepInEx en el juego"

    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin -and -not (Test-Path $winhttp)) {
        throw "Se necesita PowerShell como Administrador para escribir en $GameDir"
    }

    if ((Test-Path $winhttp) -and -not $alreadyInstalled -and -not $Force) {
        throw "Ya existe $winhttp y no es una instalacion de BepInEx. Revisalo o usa -Force."
    }

    Write-Step "extrayendo (esto puede tardar ~20 s)..."
    Expand-Archive -Path $Zip -DestinationPath $GameDir -Force

    $verFile = Join-Path $bepinexDir 'projectfm-bepinex-version.txt'
    Set-Content -Path $verFile -Value $zipInfo.BaseName -NoNewline

    Write-Step "instalado. Ficheros anadidos al juego:"
    foreach ($rel in @('winhttp.dll', 'doorstop_config.ini', '.doorstop_version', 'changelog.txt', 'BepInEx\core', 'BepInEx\plugins', 'BepInEx\patchers', 'dotnet')) {
        $p = Join-Path $GameDir $rel
        if (Test-Path $p) { Write-Host ("      {0}" -f $rel) }
    }
    if (Test-Path (Join-Path $GameDir '.doorstop_version')) {
        Write-Step ("doorstop : v{0}" -f (Get-Content (Join-Path $GameDir '.doorstop_version') -Raw).Trim())
    }

    Write-Head "Siguiente paso (manual)"
    Write-Host "  1. Arranca FM27 hasta el menu principal (tarda: genera BepInEx\interop)."
    Write-Host "  2. Cierralo y ejecuta:  .\install-bepinex.ps1 -SyncLib"
    Write-Host "  3. Revisa que existe:  $bepinexDir\LogOutput.log"
}

# ---------------------------------------------------------------- modo -SyncLib

if ($SyncLib) {
    Write-Head "Copiando DLL de BepInEx al repo para compilar"

    $coreDir = Join-Path $bepinexDir 'core'
    $interopDir = Join-Path $bepinexDir 'interop'

    if (-not (Test-Path $coreDir)) { throw "No existe $coreDir. Ejecuta primero -Apply." }

    $needed = @('BepInEx.Unity.IL2CPP.dll', 'BepInEx.Core.dll', '0Harmony.dll', 'Il2CppInterop.Runtime.dll')
    $missing = @($needed | Where-Object { -not (Test-Path (Join-Path $coreDir $_)) })
    if ($missing.Count -gt 0) { throw ("Faltan DLL en BepInEx\core: " + ($missing -join ', ')) }

    New-Item -ItemType Directory -Force -Path $LibDir | Out-Null
    Get-ChildItem -Path $coreDir -Filter '*.dll' -File | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $LibDir $_.Name) -Force
    }
    Write-Step ("{0} DLL copiadas a plugin\lib" -f @(Get-ChildItem -Path $LibDir -Filter '*.dll' -File).Count)

    if (-not (Test-Path $interopDir)) {
        Write-Warning "No existe BepInEx\interop todavia. Arranca FM27 una vez hasta el menu y vuelve a lanzar -SyncLib."
    } else {
        $interopDlls = @(Get-ChildItem -Path $interopDir -Filter '*.dll' -File)
        if ($interopDlls.Count -eq 0) {
            Write-Warning "BepInEx\interop esta vacio. Arranca FM27 una vez hasta el menu y repite."
        } else {
            $target = Join-Path $LibDir 'interop'
            New-Item -ItemType Directory -Force -Path $target | Out-Null
            $interopDlls | ForEach-Object { Copy-Item -Path $_.FullName -Destination (Join-Path $target $_.Name) -Force }
            Write-Step ("{0} DLL de interop copiadas a plugin\lib\interop" -f $interopDlls.Count)
            $hasGameAsm = @($interopDlls | Where-Object { $_.Name -match 'Assembly-CSharp' }).Count -gt 0
            if (-not $hasGameAsm) { Write-Warning "No veo Assembly-CSharp*.dll en interop: el plugin no podra referenciar los tipos del juego." }
        }
    }

    Write-Head "Compilando el plugin"
    Write-Host "  .\install-bepinex.ps1 -SyncLib -Build"
}

# ---------------------------------------------------------------- modo -Build

if ($Build) {
    Write-Head "Compilando y desplegando ProjectFM.Plugin"

    if ($libCoreCount -eq 0) {
        $libCoreCount = @(Get-ChildItem -Path $LibDir -Filter '*.dll' -File -ErrorAction SilentlyContinue).Count
    }
    if ($libCoreCount -eq 0) { throw "plugin\lib esta vacio. Ejecuta primero -SyncLib." }

    $dotnet = $null
    foreach ($candidate in @(
        (Get-Command dotnet -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
        (Join-Path $HOME '.dotnet\dotnet.exe'),
        'C:\Program Files\dotnet\dotnet.exe')) {
        if ($candidate -and (Test-Path $candidate)) { $dotnet = $candidate; break }
    }
    if (-not $dotnet) { throw "No encuentro dotnet. Instala el SDK 8 o ejecuta desde una consola con dotnet en el PATH." }
    Write-Step "dotnet   : $dotnet"

    $pluginsDir = Join-Path $bepinexDir 'plugins'
    New-Item -ItemType Directory -Force -Path $pluginsDir | Out-Null
    Write-Step "destino  : $pluginsDir"

    $proj = Join-Path $RepoRoot 'plugin\ProjectFM.Plugin\ProjectFM.Plugin.csproj'
    & $dotnet build $proj -c Release -p:BepInExPluginsDir="$pluginsDir" --nologo
    if ($LASTEXITCODE -ne 0) { throw "La compilacion del plugin fallo (codigo $LASTEXITCODE)." }

    $dll = Join-Path $pluginsDir 'ProjectFM.Plugin.dll'
    if (-not (Test-Path $dll)) { throw "La compilacion no dejo $dll" }
    Write-Step ("desplegado: {0} ({1:N0} bytes)" -f $dll, (Get-Item $dll).Length)

    Write-Head "Listo para probar"
    Write-Host "  Arranca FM27 y mira BepInEx\LogOutput.log: [EventIds] debe listar los IDs de Quick Pick."
}

if (-not $Apply -and -not $SyncLib -and -not $Build) {
    Write-Head "Dry-run: no se ha escrito nada"
    Write-Host "  Instalar en el juego (Admin) : .\install-bepinex.ps1 -Apply"
    Write-Host "  Preparar plugin/lib          : .\install-bepinex.ps1 -SyncLib"
    Write-Host "  Compilar y desplegar plugin  : .\install-bepinex.ps1 -SyncLib -Build"
    Write-Host "  Todo de una vez              : .\install-bepinex.ps1 -Apply"
}
