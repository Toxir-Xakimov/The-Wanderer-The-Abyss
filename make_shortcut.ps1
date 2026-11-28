# Creates a "Wanderer - The Abyss" icon on the Desktop that starts the game.
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$desktop = [Environment]::GetFolderPath('Desktop')
$ws = New-Object -ComObject WScript.Shell
$lnk = $ws.CreateShortcut((Join-Path $desktop 'Wanderer - The Abyss.lnk'))
$lnk.TargetPath = Join-Path $dir 'run_windows.bat'
$lnk.WorkingDirectory = $dir
$lnk.WindowStyle = 7            # start minimised, so no command window flashes up
$lnk.Description = 'Wanderer: The Abyss'
$ico = Join-Path $dir 'wanderer.ico'
if (Test-Path $ico) { $lnk.IconLocation = "$ico,0" }
$lnk.Save()
