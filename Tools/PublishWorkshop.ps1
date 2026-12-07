param([Parameter(Mandatory)][string]$ArtifactRoot, [Parameter(Mandatory)][ValidateSet("MouseShortcuts","SecondScreenPanels","WindowViews")][string]$Mod, [switch]$DryRun, [switch]$CheckOnly)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path -LiteralPath $ArtifactRoot).Path
$m = Get-Content "$root/package.json" -Raw | ConvertFrom-Json
$w = Get-Content "$root/workshop.json" -Raw | ConvertFrom-Json
$configFile = Join-Path (Split-Path $PSScriptRoot) "mods/$Mod/workshop.json"
if ((Get-FileHash $configFile).Hash -cne (Get-FileHash "$root/workshop.json").Hash -or $w.appid -cne '4348910') { throw 'Workshop binding differs from project.' }
if ($m.mod -cne $Mod -or $m.version -notmatch '^\d+\.\d+\.\d+$' -or $m.archive -cne "$Mod-$($m.version).zip") { throw 'Invalid package identity.' }
if (!$DryRun -and !$CheckOnly -and ($m.tag -cne "$Mod/v$($m.version)" -or $env:GITHUB_REF -cne "refs/tags/$($m.tag)")) { throw 'Publishing requires the selected version tag.' }
$preview = if (Test-Path -LiteralPath "$root/preview.gif") { 'preview.gif' } else { 'preview.png' }
foreach ($entry in @(
    @($m.archive, $m.archiveSha256), @('Description.zh-CN.bbcode', $m.descriptionSha256),
    @($preview, $m.previewSha256),
    @('release-notes.md', $m.notesSha256), @('workshop.json', $m.workshopSha256))) {
    if ((Get-FileHash -LiteralPath "$root/$($entry[0])").Hash -cne $entry[1]) { throw "Checksum mismatch: $($entry[0])" }
}
if ((Get-Item "$root/$preview").Length -ge 1MB) { throw 'Workshop preview must be smaller than 1 MB.' }
$stage = Join-Path $root $w.folder
$actual = @(Get-ChildItem -LiteralPath $stage -File -Recurse)
if (!$actual.Count -or $actual.Count -ne $m.files.Count) { throw 'Unexpected package contents.' }
foreach ($file in $actual) {
    $name = [IO.Path]::GetRelativePath($stage, $file.FullName).Replace('\','/')
    $entry = @($m.files | Where-Object path -CEQ $name)
    if ($entry.Count -ne 1 -or (Get-FileHash $file.FullName).Hash -cne $entry[0].sha256) { throw "Invalid package file: $name" }
}
$manifest = ([xml](Get-Content "$stage/manifest.xml" -Raw)).Mod
if ($manifest.ModVersion -cne $m.version -or $manifest.ID -cne $w.modId -or !(Test-Path "$stage/$($manifest.Assemblies.Assembly)")) { throw 'Mod manifest mismatch.' }
function Escape-Vdf([string]$value) { $value.Replace('\','\\').Replace('"','\"').Replace("`r",'') }
function Write-WorkshopPayload([string]$Id, [string]$Path) {
    $fields = [ordered]@{
        appid=$w.appid; publishedfileid=$Id; contentfolder=$stage.Replace('\','/');
        previewfile="$root/$preview".Replace('\','/');
        changenote=(Get-Content "$root/release-notes.md" -Raw)
    }
    if ($Id -eq '0') {
        $fields.title = $w.title
        $fields.description = Get-Content "$root/Description.zh-CN.bbcode" -Raw
        $fields.visibility = '0'
    }
    $vdf = '"workshopitem"' + "`n{`n"
    foreach ($field in $fields.GetEnumerator()) { $vdf += '  "' + $field.Key + '" "' + (Escape-Vdf $field.Value) + '"'+ "`n" }
    [IO.File]::WriteAllText($Path, $vdf + "}`n", [Text.UTF8Encoding]::new($false))
}
if ($DryRun) {
    $tempFile = [IO.Path]::GetTempFileName()
    try { Write-WorkshopPayload '0' $tempFile } finally { Remove-Item -LiteralPath $tempFile }
    Write-Host 'Package verified; Workshop payload prepared.'
    return
}
function Add-WorkshopRef([string]$Name) {
    gh api -X POST "repos/$env:GH_REPO/git/refs" -f "ref=refs/tags/$Name" -f "sha=$env:GITHUB_SHA" --silent
    if ($LASTEXITCODE) { throw "Could not create $Name. Inspect the Workshop and repository tags before retrying." }
}
foreach ($key in @('STEAM_USERNAME','STEAM_CONFIG_VDF_BASE64','STEAM_SESSION_KEY')) {
    if (![Environment]::GetEnvironmentVariable($key)) { throw "Missing secret: $key" }
}
. "$PSScriptRoot/SteamSession.ps1"
$steam = Join-Path ([IO.Path]::GetTempPath()) ('probably-stolen-steam-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$steam/config" -Force | Out-Null
try {
    Invoke-WebRequest 'https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip' -OutFile "$steam/steamcmd.zip"
    Expand-Archive "$steam/steamcmd.zip" $steam
    $output = & "$steam/steamcmd.exe" '+quit' 2>&1
    if ($LASTEXITCODE -notin @(0,7)) { throw 'SteamCMD initialization failed.' }
    [IO.File]::WriteAllBytes("$steam/config/config.vdf", [Convert]::FromBase64String($env:STEAM_CONFIG_VDF_BASE64))
    Restore-SteamSession $steam
    # Capture login output: never emit Steam session tokens or credentials to Actions logs.
    Push-Location $steam
    try {
        $output = & "$steam/steamcmd.exe" '+@ShutdownOnFailedCommand' '1' '+@NoPromptForPassword' '1' '+login' $env:STEAM_USERNAME '+quit' 2>&1
        if ($LASTEXITCODE -ne 0 -or ($output -join "`n") -notmatch 'Waiting for user info\.\.\.\s*OK') {
            throw 'Steam cached login failed. Refresh STEAM_CONFIG_VDF_BASE64 from an authenticated SteamCMD session; raw login output withheld.'
        }
        if ($CheckOnly) { Write-Host 'Steam cached login accepted; no Workshop upload.'; return }
        $id = [string]$w.publishedfileid
        if ($id -eq '0') {
            $refs = @(gh api --paginate "repos/$env:GH_REPO/git/matching-refs/tags/workshop-item-$Mod-" --jq '.[].ref')
            if ($LASTEXITCODE -or $refs.Count -gt 1) { throw 'Ambiguous Workshop binding.' }
            if ($refs.Count) {
                if ($refs[0] -notmatch "^refs/tags/workshop-item-$Mod-([1-9][0-9]+)$") { throw 'Invalid Workshop binding.' }
                $id = $Matches[1]
            } else { Add-WorkshopRef "workshop-bootstrap-$Mod" }
        } elseif ($id -notmatch '^[1-9][0-9]+$') { throw 'Invalid Workshop ID.' }
        $vdfPath = "$steam/workshop-upload.vdf"
        Write-WorkshopPayload $id $vdfPath
        $output = & "$steam/steamcmd.exe" '+@ShutdownOnFailedCommand' '1' '+@NoPromptForPassword' '1' '+login' $env:STEAM_USERNAME '+workshop_build_item' $vdfPath '+quit' 2>&1
        $code = $LASTEXITCODE
        if ($id -eq '0' -and (Get-Content $vdfPath -Raw) -match '"publishedfileid"\s+"([1-9][0-9]+)"') {
            $id = $Matches[1]
            Write-Host "Workshop item ID: $id"
            Add-WorkshopRef "workshop-item-$Mod-$id"
        }
        if ($code -ne 0 -or $id -eq '0') { throw "Workshop upload failed or ID unconfirmed (exit $code)." }
        $download = "$steam/steamapps/workshop/content/$($w.appid)/$id"
        for ($attempt = 1; ; $attempt++) {
            try {
                $output = & "$steam/steamcmd.exe" '+force_install_dir' $steam '+@ShutdownOnFailedCommand' '1' '+@NoPromptForPassword' '1' '+login' $env:STEAM_USERNAME '+workshop_download_item' $w.appid $id 'validate' '+quit' 2>&1
                if ($LASTEXITCODE) { throw 'Post-upload Workshop download failed.' }
                if (@(Get-ChildItem $download -File -Recurse).Count -ne $m.files.Count) { throw 'Downloaded Workshop file count mismatch.' }
                foreach ($file in $m.files) {
                    if ((Get-FileHash -LiteralPath "$download/$($file.path)").Hash -cne $file.sha256) { throw "Downloaded Workshop checksum mismatch: $($file.path)" }
                }
                break
            } catch {
                if ($attempt -ge 5) { throw }
                Write-Warning "Workshop download not yet verified (attempt $attempt). Retrying in 60 seconds."
                Start-Sleep -Seconds 60
            }
        }
        Write-Host "Workshop $id uploaded and downloaded files verified."
    } finally { Pop-Location }
} finally {
    if (Test-Path "$steam/config/config.vdf") { Save-SteamSession $steam }
    $resolved = [IO.Path]::GetFullPath($steam)
    if ($resolved.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase) -and [IO.Path]::GetFileName($resolved) -match '^probably-stolen-steam-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
