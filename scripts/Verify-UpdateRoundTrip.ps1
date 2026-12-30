# Exercise both published single-file helpers with a disposable, isolated install.
param([Parameter(Mandatory)][string]$Candidate)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$env:RUNNER_TEMP) { throw 'Run on the Windows CI worker.' }
$root = Join-Path $env:RUNNER_TEMP ('island-roundtrip-' + [guid]::NewGuid().ToString('N'))
$profileRoot = Join-Path $root 'profile'
New-Item -ItemType Directory -Path $profileRoot -Force | Out-Null
$env:ISLAND_PREVIEW = '1'
$env:ISLAND_PREVIEW_DATA = $profileRoot
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $root 'runtime'
$target = Join-Path $root 'SutraIsland.exe'
$stableHash = 'c7b40d4b69d5ec03dd993fb28b55bb095e63ba3818786a72f577d66ca846a512'
Invoke-WebRequest 'https://github.com/tanujranjith/Sutra-Island/releases/download/v1.12.0/DynamicIsland.exe' -OutFile $target
if ((Get-FileHash $target).Hash -ne $stableHash) { throw 'Wrong v1.12.0 digest' }
$settingsPath = Join-Path $profileRoot 'settings.json'
@{ HasOnboarded=$true; LaunchOnStartup=$false; Theme=5; AlbumBackdrop=$false; IslandWidth=332; SchemaVersion=18 } |
    ConvertTo-Json | Set-Content $settingsPath
function Get-PreviewProcess {
    Get-Process -Name SutraIsland -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $target }
}
function Test-UpdateHandoff([string]$Source, [string]$Expected) {
    $parentApp = Get-PreviewProcess
    if (!$parentApp) { throw 'Preview did not start' }
    $token = [guid]::NewGuid().ToString('N')
    $stage = Join-Path $root ".sutra-update-$token"
    New-Item -ItemType Directory $stage | Out-Null
    $helperFile = Join-Path $stage 'DynamicIsland.exe'
    Copy-Item $Source $helperFile
    if ((Get-FileHash $helperFile).Hash -ne $Expected) { throw 'Staged bytes do not match' }
    $ready = [Threading.EventWaitHandle]::new($false, 'ManualReset', "Local\SutraIsland.UpdateReady.$token")
    $approval = [Threading.EventWaitHandle]::new($false, 'ManualReset', "Local\SutraIsland.UpdateApproval.$token")
    try {
        $helper = Start-Process $helperFile -ArgumentList @('--apply-island-update', $parentApp.Id, $token, '--wait-for-update-approval') -PassThru
        if (!$ready.WaitOne(60000)) { throw 'No helper ready signal' }
        [void]$approval.Set()
        # End only the fixture whose exact executable we created in the test directory.
        $parentApp.Kill()
        if (!$helper.WaitForExit(125000) -or $helper.ExitCode -ne 0) { throw 'Updater handoff failed' }
        if (!(Get-PreviewProcess) -or (Get-FileHash $target).Hash -ne $Expected) { throw 'Wrong app restarted' }
        $saved = Get-Content $settingsPath -Raw | ConvertFrom-Json
        if ($saved.AlbumBackdrop -or !$saved.HasOnboarded) { throw 'Profile values were not preserved' }
        Write-Host "PASS Restarted $((Get-Item $target).VersionInfo.FileVersion) in place with saved preferences"
    } finally {
        $ready.Dispose()
        $approval.Dispose()
    }
}
try {
    Start-Process $target
    Start-Sleep -Seconds 6
    Test-UpdateHandoff $Candidate (Get-FileHash $Candidate).Hash
    if (!(Get-ChildItem (Join-Path $profileRoot 'Recovery') -Filter 'before-update-to-*.json')) { throw 'Missing preferences snapshot' }
    Test-UpdateHandoff (Join-Path $profileRoot 'Recovery/SutraIsland-1.12.0.exe') $stableHash
} finally {
    Get-PreviewProcess | ForEach-Object { $_.Kill() }
}
