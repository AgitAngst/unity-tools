# Task 5.1 in the visible test editor (tests/AuditTests/Editor/AuditTestLodSceneView.cs): a real SceneView
# is parked near, then far, with repaints; the LOD renderer states are recorded and the Edit Mode estimate
# of manual viewpoints must still count the LOD level its own model picks. Test project only — the batch
# steps (scripts\run-audit-tests.ps1) cover the same model without a SceneView. The test server editor is
# the scratch one (-auditServer); a user editor is never closed or exited by this script.
#
#   powershell -File scripts\run-lod-sceneview.ps1
param(
    [string]$Reports = "E:\dev_personal\unity-tools-scratch\reports\audit-tests"
)

. (Join-Path $PSScriptRoot "audit-server.ps1")
Start-AuditServer -Gui
$code = Invoke-AuditCommand "AuditTestsEditor.AuditTestLodSceneView.Run" @() 10
if (Test-Path (Join-Path $Reports "lod-sceneview.txt")) { Get-Content (Join-Path $Reports "lod-sceneview.txt") | Select-Object -First 40 }
Write-Host "lod-sceneview exit=$code"
exit $code
