# Deadlock eBay server setup: run setup_server.bat (once, and again after updating the kit)
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'ebay_common.ps1')

Write-Host 'Deadlock eBay - server setup' -ForegroundColor White
# files from a downloaded zip are marked "from the internet": clear that so Windows lets them run
Get-ChildItem $KitDir -File | Unblock-File -ErrorAction SilentlyContinue

Write-Step 'Deadlock folder'
if (Get-Process -Name deadlock, deadworks -ErrorAction SilentlyContinue) {
    Fail 'Close Deadlock and any running server first, then run the setup again.'
}
$deadlock = Find-Deadlock
Set-Content -Path $PathFile -Value $deadlock -Encoding ASCII
Write-Ok $deadlock
$win64 = Join-Path $deadlock 'game\bin\win64'
$citadel = Join-Path $deadlock 'game\citadel'

Write-Step '.NET 10 Runtime (Deadworks needs it)'
$netDir = Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.NETCore.App'
$net10 = Get-ChildItem $netDir -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '10.*' }
if ($net10) {
    Write-Ok ".NET $($net10[-1].Name)"
} else {
    Write-Warn2 'Not found. Opening the download page: install ".NET Runtime 10" (x64), then run this setup again.'
    Start-Process 'https://dotnet.microsoft.com/download/dotnet/10.0'
    Fail '.NET 10 Runtime is missing.'
}

Write-Step 'Deadworks (server plugin loader)'
# official releases: https://deadworks.net/  (https://github.com/Deadworks-net/deadworks)
$versionFile = Join-Path $win64 'deadworks_version.txt'  # written by this setup
$installed = if (Test-Path (Join-Path $win64 'deadworks.exe')) { if (Test-Path $versionFile) { (Get-Content $versionFile -Raw).Trim() } else { 'unknown version' } } else { $null }
$zip = $null
$upToDate = $false
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $rel = Invoke-RestMethod 'https://api.github.com/repos/Deadworks-net/deadworks/releases/latest' -Headers @{ 'User-Agent' = 'deadlock-ebay-setup' } -TimeoutSec 20
    $asset = $rel.assets | Where-Object { $_.name -like 'deadworks*.zip' } | Select-Object -First 1
    if ($installed -eq $rel.tag_name) {
        Write-Ok "already installed ($installed, the latest)"
        $upToDate = $true
    } elseif ($asset) {
        Write-Host "   downloading Deadworks $($rel.tag_name) from GitHub ($([math]::Round($asset.size / 1MB, 1)) MB)..."
        $zipPath = Join-Path $KitDir $asset.name
        Invoke-WebRequest $asset.browser_download_url -OutFile $zipPath -UseBasicParsing -TimeoutSec 300
        $zip = Get-Item $zipPath
    }
} catch {
    Write-Warn2 "could not check GitHub for the latest Deadworks ($($_.Exception.Message))"
}
if (-not $zip -and -not $installed) {
    # offline: a zip the host downloaded by hand
    $zip = Get-ChildItem $KitDir -Filter 'deadworks*.zip' -File | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $zip) {
        Fail ('Deadworks is not installed and could not be downloaded. Download deadworks-vX.X.X.zip from' +
              "`n   https://github.com/Deadworks-net/deadworks/releases , put it in this folder:`n   $KitDir`n   and run setup_server.bat again.")
    }
} elseif (-not $zip -and -not $upToDate) {
    Write-Ok "installed ($installed; could not check for a newer version)"
}
if ($zip) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($zip.FullName)
    try {
        if (-not ($archive.Entries | Where-Object { $_.FullName -eq 'game/bin/win64/deadworks.exe' })) {
            Fail "$($zip.Name) does not look like a Deadworks release (no game/bin/win64/deadworks.exe inside)."
        }
        foreach ($e in $archive.Entries) {
            if (-not $e.Name) { continue } # folders
            $target = Join-Path $deadlock ($e.FullName.Replace('/', '\'))
            New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $target, $true)
        }
    } finally { $archive.Dispose() }
    $tag = [regex]::Match($zip.Name, 'v\d+(\.\d+)+').Value
    if ($tag) { Set-Content -Path $versionFile -Value $tag -Encoding ASCII }
    Write-Ok "installed from $($zip.Name)"
}

Write-Step 'eBay server plugin'
$plugins = Join-Path $win64 'managed\plugins'
New-Item -ItemType Directory -Force -Path $plugins | Out-Null
Copy-Item (Join-Path $KitDir 'EBayPlugin.dll') $plugins -Force
# an older copy parked by another mode's switch would come back later: drop it
Remove-Item (Join-Path $win64 'managed\plugins_disabled\EBayPlugin.dll') -Force -ErrorAction SilentlyContinue
Write-Ok "EBayPlugin.dll -> $plugins"
$ebayCfg = Join-Path $win64 'configs\EBayPlugin\EBayPlugin.jsonc'
if (Test-Path $ebayCfg) {
    # an old settings file keeps old values: it is saved as .bak and the plugin makes a new one with the current defaults on the first server start
    Move-Item $ebayCfg "$ebayCfg.bak" -Force
    Write-Ok "old settings replaced with the defaults (your old file: $ebayCfg.bak)"
}
Write-Ok "settings: $ebayCfg (made on the first server start)"
Disable-OtherModes $win64

Write-Step 'Auction panel for you (Deadworks client UI)'
$mine = Join-Path $citadel 'addons\pak92_dir.vpk'
$others = @(Find-DeadworksUi $deadlock | Where-Object { $_.FullName -ne $mine })
if ($others.Count -gt 0) {
    Write-Ok "already installed: $($others[0].Name) (not copying a second one)"
} else {
    New-Item -ItemType Directory -Force -Path (Split-Path $mine) | Out-Null
    Copy-Item (Join-Path $KitDir 'pak92_dir.vpk') $mine -Force
    Write-Ok "pak92_dir.vpk -> $(Split-Path $mine)"
}

Write-Step 'gameinfo.gi (lets friends join over Steam)'
if (Set-GameinfoP2P $deadlock) { Write-Ok 'added 2 lines (backup: gameinfo.gi.before_ebay)' } else { Write-Ok 'already set' }

Write-Host "`nDone. Start the server with start_ebay_server.bat" -ForegroundColor Green
Read-Host "`nPress Enter to close"
