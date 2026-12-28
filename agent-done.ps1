# Dipanggil oleh hook "Stop" Antigravity
$raw = [Console]::In.ReadToEnd()

try {
    $data = $raw | ConvertFrom-Json
    # fullyIdle = false berarti masih ada pekerjaan di belakang layar
    if ($data.fullyIdle -ne $false) {
        $signal = [System.Threading.EventWaitHandle]::OpenExisting('ClipboardOverlay_AgentDone')
        [void]$signal.Set()
    }
} catch { }   # overlay tidak jalan: abaikan, jangan ganggu agent

'{"decision":"allow"}'