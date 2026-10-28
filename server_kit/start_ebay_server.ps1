# Starts the Deadlock eBay server (Deadworks + EBayPlugin) on this PC
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'ebay_common.ps1')

if (-not (Test-Path $PathFile)) { Fail 'Run setup_server.bat first.' }
$deadlock = (Get-Content $PathFile -Raw).Trim()
if (-not (Test-DeadlockDir $deadlock)) { Fail "Deadlock not found at $deadlock. Run setup_server.bat again." }
$win64 = Join-Path $deadlock 'game\bin\win64'
if (-not (Test-Path (Join-Path $win64 'deadworks.exe'))) { Fail 'Deadworks is missing (a game update can remove it). Run setup_server.bat again.' }
if (Get-Process -Name deadworks -ErrorAction SilentlyContinue) { Fail 'A server is already running (close its window first).' }

# the eBay plugin in, other game modes out (they may have been switched since the setup)
$plugins = Join-Path $win64 'managed\plugins'
if (-not (Test-Path (Join-Path $plugins 'EBayPlugin.dll'))) {
    New-Item -ItemType Directory -Force -Path $plugins | Out-Null
    Copy-Item (Join-Path $KitDir 'EBayPlugin.dll') $plugins -Force
    Write-Ok 'EBayPlugin.dll put back into managed\plugins'
}
Disable-OtherModes $win64

# game updates can replace gameinfo.gi: put the Steam join lines back
if (Set-GameinfoP2P $deadlock) { Write-Ok 'gameinfo.gi: Steam join lines added again (the game was updated)' }

# server rules that the game reads at start
Copy-Item (Join-Path $KitDir 'server.cfg') (Join-Path $deadlock 'game\citadel\cfg\server.cfg') -Force

$map = 'dl_midtown'
$serverArgs = @('-dedicated', '-console', '-insecure', '-allow_no_lobby_connect', '-usercon',
    '+tv_citadel_auto_record', '0', '+spec_replay_enable', '0', '+tv_enable', '0', '+citadel_upload_replay_enabled', '0',
    '+hostport', '27016', '+map', $map)
$server = Start-Process -FilePath (Join-Path $win64 'deadworks.exe') -ArgumentList $serverArgs -WorkingDirectory $win64 -PassThru

# when you also play on this PC: give the server high priority and its own half of the CPU threads
Start-Sleep -Seconds 2
try {
    $server.PriorityClass = 'High'
    $n = [Environment]::ProcessorCount
    if ($n -ge 8) {
        $all = [int64][math]::Pow(2, $n) - 1
        $low = [int64][math]::Pow(2, [math]::Floor($n / 2)) - 1
        $server.ProcessorAffinity = [IntPtr]($all - $low)
        Write-Ok "server uses CPU threads $([math]::Floor($n / 2))-$($n - 1) of 0-$($n - 1)"
    }
} catch { Write-Warn2 "could not set server priority: $($_.Exception.Message)" }

Write-Host @"

Server is starting (map $map, port 27016). Wait until the map has loaded in the server window.

  You (this PC):  start Deadlock, press F7 (enable the console in Settings first) and type
                  connect localhost:27016
  Friends:        in the SERVER window type  status  and copy the steamid, e.g. [A:1:1234567890:12345]
                  Friends press F7 and type  connect [A:1:1234567890:12345]
                  The steamid changes every time the server starts.

Settings: $win64\configs\EBayPlugin\EBayPlugin.jsonc  (type dw_reloadconfig in the server window after editing)
"@
Read-Host 'Press Enter to close this window (the server keeps running)'
