' Jalankan Friday tanpa jendela terminal (klik dua kali file ini)
folder = CreateObject("Scripting.FileSystemObject").GetParentFolderName(WScript.ScriptFullName)
command = "powershell -NoProfile -ExecutionPolicy Bypass -File """ & folder & "\ClipboardOverlay.ps1"""
CreateObject("WScript.Shell").Run command, 0, False
