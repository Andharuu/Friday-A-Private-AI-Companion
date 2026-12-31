' Buka pengaturan Friday tanpa jendela terminal (klik dua kali file ini)
folder = CreateObject("Scripting.FileSystemObject").GetParentFolderName(WScript.ScriptFullName)
CreateObject("WScript.Shell").CurrentDirectory = folder
CreateObject("WScript.Shell").Run "pythonw """ & folder & "\friday_settings.py""", 0, False
