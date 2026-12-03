# Hallow Messages's own uninstaller (run from Windows Settings > Apps, or directly). Your texts stay on your phone; Hallow Remote keeps its own copy until you use its Forget.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Messages'
Add-Type -AssemblyName System.Windows.Forms
$keep = [System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Messages?`n`nKeep its settings (in %APPDATA%\HallowMessages)?`n`nYes = keep them, No = remove them too.", 'Uninstall Hallow Messages', 'YesNoCancel', 'Question')
if ($keep -eq 'Cancel') { return }
$exe = Join-Path $dest 'HallowMessages.exe'
if ((Get-Process HallowMessages -ErrorAction SilentlyContinue) -and (Test-Path $exe)) {
    $r = & $exe --cmd quit
    if ($r -like 'error busy*') { [System.Windows.Forms.MessageBox]::Show('Hallow Messages is sending a text right now. Try again in a moment.', 'Hallow Messages') | Out-Null; return }
    Start-Sleep -Seconds 2
}
Get-Process HallowMessages -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 600
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Messages.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowMessages' -Recurse -ErrorAction SilentlyContinue
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'HallowMessages' -ErrorAction SilentlyContinue   # if Hallow Setup added tray start
if ($keep -eq 'No') { Remove-Item (Join-Path $env:APPDATA 'HallowMessages') -Recurse -Force -ErrorAction SilentlyContinue }   # settings, pins and read marks, status.json, crash reports
# the folder holds this script, so remove it a moment after we exit
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show('Hallow Messages is uninstalled.', 'Hallow Messages') | Out-Null
