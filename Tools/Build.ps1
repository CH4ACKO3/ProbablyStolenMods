param(
    [Parameter(Mandatory)][ValidateSet('MouseShortcuts','SecondScreenPanels','WindowViews')][string]$Mod,
    [string]$GameDir = $env:PROBABLY_STOLEN_DIR, [string]$ManagedDir, [string]$Tag,
    [string]$OutputDir
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot
$project = Join-Path $root "mods/$Mod"
if (!$ManagedDir) { $ManagedDir = Join-Path $GameDir 'Probably Stolen_Data/Managed' }
$ManagedDir = (Resolve-Path -LiteralPath $ManagedDir).Path
if (!$OutputDir) { $OutputDir = "$root/artifacts/$Mod" }
$package = Join-Path $OutputDir 'package'
if (Test-Path $package) { throw "Package already exists: $package. Choose a fresh -OutputDir." }
$w = Get-Content "$project/workshop.json" -Raw | ConvertFrom-Json
$manifest = ([xml](Get-Content "$project/manifest.xml" -Raw)).Mod
$proj = @(Get-ChildItem "$project/source/*.csproj")
if ($proj.Count -ne 1) { throw 'Expected one mod project.' }
$version = ([xml](Get-Content $proj[0].FullName -Raw)).Project.PropertyGroup.Version
if ($version -cne $manifest.ModVersion -or $w.modId -cne $manifest.ID -or ($Tag -and $Tag -cne "$Mod/v$version")) { throw 'Mod, version or tag mismatch.' }
dotnet build $proj[0].FullName -c Release -o "$OutputDir/build" "-p:ManagedDir=$ManagedDir" -p:EnableNETAnalyzers=true -p:AnalysisLevel=latest -warnaserror
if ($LASTEXITCODE) { throw 'Build failed.' }
$stage = Join-Path $package $w.folder
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item -LiteralPath "$OutputDir/build/$($manifest.Assemblies.Assembly)", "$project/manifest.xml", "$project/LICENSE" -Destination $stage
foreach ($name in $w.include) { Copy-Item -Recurse -LiteralPath "$project/$name" -Destination $stage }
Copy-Item "$project/$($w.descriptions)/Description.*.bbcode" $package
$preview = if (Test-Path -LiteralPath "$project/artwork/preview.gif") { 'preview.gif' } else { 'preview.png' }
Copy-Item -LiteralPath "$project/workshop.json","$project/artwork/$preview" -Destination $package
Copy-Item -LiteralPath "$project/releases/$version.md" -Destination "$package/release-notes.md"
$archive = "$Mod-$version.zip"
Compress-Archive -LiteralPath $stage -DestinationPath "$package/$archive"
$files = @(Get-ChildItem -LiteralPath $stage -File -Recurse | Sort-Object FullName | ForEach-Object {
    @{ path=[IO.Path]::GetRelativePath($stage,$_.FullName).Replace('\','/'); sha256=(Get-FileHash $_.FullName).Hash }
})
@{ mod=$Mod; version=$version; tag=$Tag; archive=$archive; archiveSha256=(Get-FileHash "$package/$archive").Hash; files=$files;
   descriptionSha256=(Get-FileHash "$package/Description.zh-CN.bbcode").Hash; previewSha256=(Get-FileHash "$package/$preview").Hash;
   notesSha256=(Get-FileHash "$package/release-notes.md").Hash; workshopSha256=(Get-FileHash "$package/workshop.json").Hash
} | ConvertTo-Json -Depth 4 | Set-Content "$package/package.json" -Encoding utf8NoBOM
Write-Host "Package ready: $package/$archive"
