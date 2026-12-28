# Pasang Friday: paket Python, model suara, config, dan shortcut Startup.
# Jalankan: powershell -ExecutionPolicy Bypass -File .\install.ps1
param([switch]$NoStartup)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Check($step) { if ($LASTEXITCODE -ne 0) { throw "Gagal: $step" } }

if (-not (Get-Command python -ErrorAction SilentlyContinue)) {
    throw 'Python belum terpasang atau tidak ada di PATH.'
}

Write-Host '1/4 Memasang paket Python...'
python -m pip install -r requirements.txt; Check 'pip install'

if (-not (Test-Path config.json)) {
    Copy-Item config.example.json config.json
    Write-Host '2/4 config.json dibuat dari contoh.'
} else {
    Write-Host '2/4 config.json sudah ada, tidak diubah.'
}

Write-Host '3/4 Mengunduh model suara (ratusan MB)...'
python friday_ears.py --setup; Check 'unduh model'

$link = Join-Path ([Environment]::GetFolderPath('Startup')) 'ClipboardOverlay.lnk'
if ($NoStartup) {
    Write-Host '4/4 Shortcut Startup dilewati.'
} else {
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
    $shortcut.TargetPath = 'wscript.exe'
    $shortcut.Arguments = "`"$PSScriptRoot\friday.vbs`""
    $shortcut.WorkingDirectory = $PSScriptRoot
    $shortcut.IconLocation = "$PSScriptRoot\friday.ico"
    $shortcut.Save()
    Write-Host '4/4 Shortcut Startup dibuat.'
}
Write-Host 'Selesai.'
