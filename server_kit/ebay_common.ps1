# Shared helpers for setup_server.ps1 and start_ebay_server.ps1 (Windows PowerShell 5.1)
$ErrorActionPreference = 'Stop'
$KitDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$PathFile = Join-Path $KitDir 'deadlock_path.txt'

function Write-Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Write-Ok($text)   { Write-Host "   OK  $text" -ForegroundColor Green }
function Write-Warn2($text){ Write-Host "   !!  $text" -ForegroundColor Yellow }
function Fail($text) {
    Write-Host "`n   ERROR: $text" -ForegroundColor Red
    Read-Host "`nPress Enter to close"
    exit 1
}

function Test-DeadlockDir($dir) {
    return $dir -and (Test-Path (Join-Path $dir 'game\citadel\gameinfo.gi'))
}

# Deadlock folder: saved path, then every Steam library, then ask
function Find-Deadlock {
    if (Test-Path $PathFile) {
        $saved = (Get-Content $PathFile -Raw).Trim()
        if (Test-DeadlockDir $saved) { return $saved }
    }
    $libs = @()
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if ($steam) {
        $libs += $steam
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) {
            foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) { $libs += $m.Groups[1].Value.Replace('\\', '\') }
        }
    }
    foreach ($lib in $libs) {
        $dir = Join-Path $lib 'steamapps\common\Deadlock'
        if (Test-DeadlockDir $dir) { return (Resolve-Path $dir).Path }
    }
    Write-Warn2 'Could not find Deadlock automatically.'
    while ($true) {
        $dir = (Read-Host '   Paste your Deadlock folder (the one that contains "game"), e.g. D:\SteamLibrary\steamapps\common\Deadlock').Trim('"', ' ')
        if (Test-DeadlockDir $dir) { return (Resolve-Path $dir).Path }
        Write-Warn2 "No game\citadel\gameinfo.gi in: $dir"
    }
}

# Friends join over Steam (no port forwarding): the dedicated server needs P2P listening.
# A game update can replace gameinfo.gi, so this runs on every start too.
function Set-GameinfoP2P($deadlock) {
    $gi = Join-Path $deadlock 'game\citadel\gameinfo.gi'
    $text = [IO.File]::ReadAllText($gi)
    $new = $text
    if ($new -notmatch 'CreateListenSocketP2P') {
        $new = ([regex]'(NetworkSystem\s*\r?\n\s*\{)').Replace($new, '$1' + "`r`n`t`tCreateListenSocketP2P`t2 // Deadlock dedicated server (Steam join)", 1)
    }
    if ($new -notmatch 'net_p2p_listen_dedicated') {
        $new = ([regex]'(ConVars\s*\r?\n\s*\{[ \t]*)').Replace($new, '$1' + "`r`n`t`t`"net_p2p_listen_dedicated`"  `"1`" // Deadlock dedicated server (Steam join)", 1)
    }
    if ($new -eq $text) { return $false }
    if ($new -notmatch 'CreateListenSocketP2P' -or $new -notmatch 'net_p2p_listen_dedicated') {
        Fail 'gameinfo.gi has an unexpected layout (game update?). The server kit needs an update.'
    }
    $backup = "$gi.before_ebay"
    if (-not (Test-Path $backup)) { Copy-Item $gi $backup }
    [IO.File]::WriteAllText($gi, $new, (New-Object Text.UTF8Encoding $false))
    return $true
}

# a .vpk in addons that holds Deadworks' client UI (any name: mod managers rename files)
function Find-DeadworksUi($deadlock) {
    $addons = Join-Path $deadlock 'game\citadel\addons'
    if (-not (Test-Path $addons)) { return @() }
    $found = @()
    foreach ($f in Get-ChildItem $addons -Filter '*_dir.vpk' -File) {
        if ($f.Length -gt 50MB) { continue }
        $bytes = [IO.File]::ReadAllBytes($f.FullName)
        if ([Text.Encoding]::ASCII.GetString($bytes).Contains('dw_bootstrap')) { $found += $f }
    }
    return $found
}

# other game-mode plugins would run their rules on top of eBay's: park them in managed\plugins_disabled
function Disable-OtherModes($win64) {
    $plugins = Join-Path $win64 'managed\plugins'
    $parked = Join-Path $win64 'managed\plugins_disabled'
    foreach ($name in @('X10ServerPlugin.dll')) {
        $dll = Join-Path $plugins $name
        if (Test-Path $dll) {
            New-Item -ItemType Directory -Force -Path $parked | Out-Null
            Move-Item $dll (Join-Path $parked $name) -Force
            Write-Ok "$name moved to managed\plugins_disabled (another game mode; move it back to play that mode)"
        }
    }
}
