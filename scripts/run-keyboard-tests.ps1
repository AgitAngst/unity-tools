# Functional keyboard test on the real AuditorWindow in the visible test editor
# (tests\AuditTests\Editor\AuditTestKeyboard.cs): SendEvent clicks/keys at rects captured
# from OnGUI Repaint — card Tab/Space/Return, info toggle, delayed budget field + Save-to-file.
# Report: unity-tools-scratch\reports\keyboard-live2.txt. Exit code 0 = all checks passed.
param()

. (Join-Path $PSScriptRoot "audit-server.ps1")
Start-AuditServer -Gui
$code = Invoke-AuditCommand "AuditTestsEditor.AuditTestKeyboard.Run" @() 10
$report = "E:\dev_personal\unity-tools-scratch\reports\keyboard-live2.txt"
if (Test-Path $report) { Get-Content $report }
Write-Host "keyboard test exit=$code"
exit $code
