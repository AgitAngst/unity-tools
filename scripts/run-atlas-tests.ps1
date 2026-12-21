param([switch]$Linear, [switch]$Package, [switch]$Shots)
$ErrorActionPreference = "Stop"
$repo = Split-Path $PSScriptRoot
$root = "E:\dev_personal\unity-tools-scratch\AtlasTests2019"
$unity = "C:\Program Files\Unity\Hub\Editor\2019.4.41f2\Editor\Unity.exe"
$log = Join-Path $root "atlas-$Linear.log"
New-Item -ItemType Directory -Force "$root\Assets","$root\Packages","$root\ProjectSettings","$root\Temp" | Out-Null
if (Test-Path "$root\Temp\UnityLockfile") { throw "Atlas project in use" }
$env:TEMP = $env:TMP = "$root\Temp"
'{"dependencies":{"com.unity.modules.imgui":"1.0.0","com.unity.modules.imageconversion":"1.0.0"}}' |
    Set-Content "$root\Packages\manifest.json" -Encoding Ascii
"m_EditorVersion: 2019.4.41f2" | Set-Content "$root\ProjectSettings\ProjectVersion.txt" -Encoding Ascii
Copy-Item "$repo\TextureAtlasBuilder" "$root\Assets" -Recurse -Force
Copy-Item "$repo\tests\AtlasTests" "$root\Assets" -Recurse -Force
$argsList = @("-batchmode","-quit","-projectPath",$root,"-logFile",$log,"-executeMethod","UnityTools.Atlas.AtlasTests.Run")
if ($Package) { $argsList += "-atlasPackage" }
if ($Shots) {
    $log = Join-Path $root "shots.log"
    $env:ATLAS_SHOT_SCRIPT = Join-Path $PSScriptRoot "window-shot.ps1"
    $argsList = @("-projectPath",$root,"-logFile",$log,"-executeMethod","UnityTools.Atlas.AtlasShots.Run")
}
$settings = "$root\ProjectSettings\ProjectSettings.asset"
if (Test-Path $settings) {
    $yaml = [IO.File]::ReadAllText($settings) -replace 'm_ActiveColorSpace: \d+', "m_ActiveColorSpace: $([int]$Linear.IsPresent)"
    [IO.File]::WriteAllText($settings, $yaml)
} elseif ($Linear) { throw "Run the Gamma test once to initialize this project." }
$proc = Start-Process $unity -ArgumentList $argsList -PassThru -Wait
$errors = Select-String -Path $log -Pattern "error CS|Shader error|Exception:|doesn't have a texture|Aborting|GUI Error|Invalid GUILayout"
$errors | Select-Object -First 5
$space = if ($Linear) { "Linear" } else { "Gamma" }
if ($Shots) { $space = "Shots" }
$result = Select-String -Path $log -SimpleMatch "[AtlasTests] PASS $space"
$result
if ($proc.ExitCode -ne 0 -or !$result -or $errors) { exit 1 }
