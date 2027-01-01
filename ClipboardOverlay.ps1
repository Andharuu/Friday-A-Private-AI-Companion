# Friday - overlay dan asisten suara untuk Windows 11 (PowerShell 5.1)
# Exit: Ctrl+Alt+Q | Briefing: Ctrl+Alt+B | Bicara: Ctrl+Alt+Space
$sources = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter *.cs | ForEach-Object { $_.FullName }

Add-Type -Path $sources `
    -ReferencedAssemblies System,System.Core,System.Windows.Forms,System.Drawing,System.Speech,System.Web.Extensions

[ClipboardOverlay]::Run($PSScriptRoot)
