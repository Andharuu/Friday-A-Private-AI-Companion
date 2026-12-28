# Jalankan sekali (butuh Python + internet). Ganti suara/kalimat lalu jalankan lagi.
$voice = 'en-GB-SoniaNeural'     # wanita British. Bahasa Indonesia: id-ID-GadisNeural
$lines = @{
    morning   = 'Good morning, Andharu. All systems are online.'
    afternoon = 'Good afternoon, Andharu. All systems are online.'
    evening   = 'Good evening, Andharu. All systems are online.'
    agent     = 'Sir, your agent has finished the task.'
}

$dir = Join-Path $PSScriptRoot 'voice'
New-Item -ItemType Directory -Force -Path $dir | Out-Null

python -m pip install edge-tts
foreach ($name in $lines.Keys) {
    python -m edge_tts --voice $voice --text $lines[$name] --write-media (Join-Path $dir "$name.mp3")
}
Write-Host "Selesai. File suara ada di $dir"