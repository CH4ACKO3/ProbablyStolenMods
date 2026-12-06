$ErrorActionPreference = 'Stop'
$repo = 'CH4ACKO3/SecondScreenPanels'
$directory = Join-Path $env:LOCALAPPDATA 'SecondScreenPanels/SteamCMD'
$steam = Join-Path $directory 'steamcmd.exe'
if (!(Test-Path -LiteralPath $steam)) {
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    $installed = Get-Command steamcmd.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($installed) {
        Copy-Item -LiteralPath $installed.Source -Destination $steam
    } else {
        $archive = Join-Path $directory 'steamcmd.zip'
        Invoke-WebRequest 'https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip' -OutFile $archive
        Expand-Archive -LiteralPath $archive -DestinationPath $directory -Force
    }
}
$account = Read-Host 'Steam login name'
if ($account -notmatch '^[a-zA-Z0-9_]+$') { throw 'Enter the Steam account login name.' }
Push-Location $directory
try {
    & $steam '+quit'
    if ($LASTEXITCODE -notin @(0,7)) { throw 'SteamCMD initialization failed.' }
    & $steam '+login' $account '+quit'
    if ($LASTEXITCODE -ne 0) { throw 'SteamCMD login failed.' }
} finally { Pop-Location }
if (!(Test-Path -LiteralPath "$directory/config/config.vdf")) { throw 'SteamCMD login configuration was not created.' }
$account | gh secret set STEAM_USERNAME --repo $repo --env steam-workshop
if ($LASTEXITCODE) { throw 'Setting STEAM_USERNAME failed.' }
Write-Host "Next: follow step 2 in https://github.com/$repo/blob/main/docs/Publishing.md to authorize this new session."
