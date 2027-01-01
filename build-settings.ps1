# Build native Friday Settings (Windows Forms, .NET Framework 4)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw 'C# compiler (.NET Framework 4) not found.' }
& $csc /nologo /target:winexe /optimize+ /platform:anycpu `
  /win32icon:friday.ico /out:FridaySettings.exe `
  /reference:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Web.Extensions.dll `
  settings\FridaySettings.cs src\Theme.cs src\Mascot.cs
if ($LASTEXITCODE -ne 0) { throw 'FridaySettings build failed.' }
Write-Host 'Built FridaySettings.exe'
