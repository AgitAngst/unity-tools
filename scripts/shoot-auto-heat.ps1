# Screenshot of the SceneView heat spheres of the Viewpoints tab (3.2.0 review follow-up):
# the GUI test server opens the auditor on the Viewpoints tab with placed+estimated points,
# parks the Scene view over them, and the whole editor window is captured by title.
#
#   powershell -File scripts\shoot-auto-heat.ps1
param(
    [string]$Out = "E:\dev_personal\unity-tools-scratch\reports\shots\auto-heat-ru.png"
)

. (Join-Path $PSScriptRoot "audit-server.ps1")
Start-AuditServer -Gui

New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
Remove-Item ($Out + ".ready"), ($Out + ".done") -Force -ErrorAction SilentlyContinue
$code = Invoke-AuditCommand "AuditTestsEditor.AuditTestShots.Shot" @("-shotOut", $Out, "-shotLang", "ru", "-shotAutoHeat") 3
if (-not (Test-Path ($Out + ".ready")))
{
    Write-Output "heat shot did not become ready (code $code)"
    exit 1
}
& (Join-Path $PSScriptRoot "window-shot.ps1") -Title "TestProject2019" -Out $Out
$shot = $LASTEXITCODE
New-Item -ItemType File -Force ($Out + ".done") | Out-Null
Start-Sleep -Seconds 2
exit $shot
