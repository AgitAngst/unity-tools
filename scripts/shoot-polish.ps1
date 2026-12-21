# Before/after screenshot set for the polish-auditor-interface change: same test scene and data,
# explicitly set window sizes (560x460 minimum and 900x640 wide), all eight tabs, first-run screen,
# optimize preview and fix confirmation, RU/EN. Dark skin is the default editor skin; light skin is
# switched on before the run and restored to dark after (guideline section 9).
#
#   powershell -File scripts\shoot-polish.ps1 -Out E:\...\reports\shots-before340
#   powershell -File scripts\shoot-polish.ps1 -Out E:\...\reports\shots-after340 -Skin light
param(
    [string]$Out = "E:\dev_personal\unity-tools-scratch\reports\shots-before340",
    [ValidateSet("dark", "light")][string]$Skin = "dark",
    [string[]]$Only = @()
)

. (Join-Path $PSScriptRoot "audit-server.ps1")

$Only = @($Only | ForEach-Object { $_ -split "," } | Where-Object { $_ })
New-Item -ItemType Directory -Force $Out | Out-Null
Start-AuditServer -Gui

# name suffix, language, extra arguments. Sizes are set in code (-shotWidth/-shotHeight), never inferred.
$shots = @()
foreach ($lang in @("ru", "en")) {
    $shots += @(
        @("empty-$lang", $lang, @("-shotEmpty", "-shotWidth", "560", "-shotHeight", "460")),
        @("empty-wide-$lang", $lang, @("-shotEmpty", "-shotWidth", "900", "-shotHeight", "640")),
        @("problems-$lang", $lang, @("-shotExpand", "critical", "-shotWidth", "560", "-shotHeight", "460")),
        @("problems-wide-$lang", $lang, @("-shotExpand", "critical", "-shotWidth", "900", "-shotHeight", "640")),
        @("bars-$lang", $lang, @("-shotGain", "off", "-shotBars", "-shotPoint", "-shotWidth", "560", "-shotHeight", "460")),
        @("viewpoints-$lang", $lang, @("-shotTab", "1", "-shotViewpoints", "-shotWidth", "560", "-shotHeight", "460")),
        @("viewpoints-wide-$lang", $lang, @("-shotTab", "1", "-shotViewpoints", "-shotWidth", "900", "-shotHeight", "640")),
        @("lightmap-$lang", $lang, @("-shotTab", "2", "-shotScan", "-shotWidth", "560", "-shotHeight", "460")),
        @("lightmap-wide-$lang", $lang, @("-shotTab", "2", "-shotScan", "-shotWidth", "900", "-shotHeight", "640")),
        @("light-objects-$lang", $lang, @("-shotTab", "3", "-shotLight", "objects", "-shotWidth", "560", "-shotHeight", "460")),
        @("light-objects-wide-$lang", $lang, @("-shotTab", "3", "-shotLight", "objects", "-shotWidth", "900", "-shotHeight", "640")),
        @("light-shadows-$lang", $lang, @("-shotTab", "3", "-shotLight", "shadows", "-shotWidth", "560", "-shotHeight", "460")),
        @("light-shadows-wide-$lang", $lang, @("-shotTab", "3", "-shotLight", "shadows", "-shotWidth", "900", "-shotHeight", "640")),
        @("heavy-$lang", $lang, @("-shotTab", "4", "-shotHeavy", "tris", "-shotWidth", "560", "-shotHeight", "460")),
        @("heavy-wide-$lang", $lang, @("-shotTab", "4", "-shotHeavy", "tris", "-shotWidth", "900", "-shotHeight", "640")),
        @("budgets-$lang", $lang, @("-shotTab", "5", "-shotWidth", "560", "-shotHeight", "460")),
        @("budgets-wide-$lang", $lang, @("-shotTab", "5", "-shotWidth", "900", "-shotHeight", "640")),
        @("profiler-$lang", $lang, @("-shotTab", "6", "-shotWidth", "560", "-shotHeight", "460")),
        @("profiler-wide-$lang", $lang, @("-shotTab", "6", "-shotWidth", "900", "-shotHeight", "640")),
        @("history-$lang", $lang, @("-shotTab", "7", "-shotHistory", "-shotWidth", "560", "-shotHeight", "460")),
        @("history-trends-$lang", $lang, @("-shotTab", "7", "-shotHistory", "-shotTrendsOpen", "-shotWidth", "560", "-shotHeight", "460")),
        @("history-wide-$lang", $lang, @("-shotTab", "7", "-shotHistory", "-shotWidth", "900", "-shotHeight", "640")),
        @("auto-preview-$lang", $lang, @("-shotAutoOptimize", "-shotWidth", "560", "-shotHeight", "460")),
        @("fixconfirm-$lang", $lang, @("-shotFixConfirm", "-shotWidth", "560", "-shotHeight", "460"))
    )
}

if ($Skin -eq "light") {
    $code = Invoke-AuditCommand "AuditTestsEditor.AuditTestShots.SetLightSkin" @() 3
    Write-Output "set light skin: $code"
    Start-Sleep -Seconds 3
}

try {
    foreach ($shot in $shots) {
        $name = $shot[0] + "-" + $Skin
        if ($Only.Count -gt 0 -and $Only -notcontains $name -and $Only -notcontains $shot[0]) { continue }
        $png = Join-Path $Out "$name.png"
        Remove-Item "$png.ready", "$png.done" -ErrorAction SilentlyContinue
        $command = Send-AuditCommand "AuditTestsEditor.AuditTestShots.Shot" (@("-shotOut", $png, "-shotLang", $shot[1], "-shotSkin", $Skin) + $shot[2])
        $deadline = (Get-Date).AddMinutes(5)
        while (-not (Test-Path "$png.ready") -and (Test-AuditServer) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
        if (Test-Path "$png.ready") {
            $title = Get-Content "$png.ready" -Raw -Encoding UTF8
            & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "window-shot.ps1") -Title $title.Trim() -Out $png
        } else { Write-Output "$name : window did not open" }
        Set-Content -Path "$png.done" -Value "done"
        $code = Wait-AuditResult $command 3
        if ($code -ne 0) { Write-Output "$name : shot command answered $code" }
        Remove-Item "$png.ready", "$png.done" -ErrorAction SilentlyContinue
    }
} finally {
    if ($Skin -eq "light") {
        $code = Invoke-AuditCommand "AuditTestsEditor.AuditTestShots.SetDarkSkin" @() 3
        Write-Output "restore dark skin: $code"
    }
}
Write-Output "shots in $Out"
