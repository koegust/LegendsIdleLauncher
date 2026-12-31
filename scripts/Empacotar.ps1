[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Versao,
    [ValidatePattern('^https://[A-Za-z0-9.-]+/[A-Za-z0-9._/-]+$')][string]$Canal,
    [ValidatePattern('^[0-9]{17,20}$')][string]$DiscordAppId,
    [string]$Notas
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ($Notas) { $Notas = (Resolve-Path -LiteralPath $Notas -ErrorAction Stop).Path }
Push-Location $root
try {
    $cli = Join-Path $root 'obj\VelopackCli'
    $vpk = Join-Path $cli 'vpk.exe'
    if (!(Test-Path -LiteralPath $vpk)) {
        dotnet tool install vpk --version 1.2.161 --tool-path $cli
        if ($LASTEXITCODE) { throw 'Falha ao preparar Velopack.' }
    }
    $app = Join-Path $root "obj\Pacotes\$Versao"
    if (Test-Path -LiteralPath $app) { throw 'Esta versao ja foi preparada. Use uma nova versao ou confira a pasta obj\Pacotes.' }
    $output = Join-Path $root "bin\Pacotes\$Versao"
    if (Test-Path -LiteralPath $output) { throw 'A pasta de saida desta versao ja existe.' }
    dotnet publish LegendsIdleLauncher.csproj -c Release -r win-x64 --self-contained true -o $app "-p:Version=$Versao" "-p:LauncherFeed=$Canal" "-p:DiscordAppId=$DiscordAppId" -p:IncludeSourceRevisionInInformationalVersion=false -p:SatelliteResourceLanguages=pt-BR -p:DebugType=None -p:DebugSymbols=false -warnaserror
    if ($LASTEXITCODE) { throw 'Falha na compilacao.' }
    $notesPath = & "$root\scripts\Notas.ps1" -Notas $Notas -Pasta (Split-Path $app -Parent)
    # Velopack instala em LocalAppData/packId. LegendsIdleLauncher e reservado para dados do usuario.
    $packId = 'LegendsIdleLauncherApp'
    & $vpk pack --releaseNotes $notesPath --runtime win-x64 --framework webview2 --shortcuts None --channel win --splashImage Assets\Setup.png --splashProgressColor '#E5BE70' --packAuthors koegust --packId $packId --packTitle 'Legends Idle Launcher' --packVersion $Versao --packDir $app --outputDir $output --icon Assets\Launcher.ico --mainExe LegendsIdleLauncher.exe --noPortable
    if ($LASTEXITCODE) { throw 'Falha ao criar o pacote.' }
    # Preservar o link de download publico independentemente do nome interno.
    $engine = Join-Path $output "$packId-win-Setup.exe"
    & "$PSScriptRoot\Installer\Build.ps1" -Engine $engine -App $app -Version $Versao -OutputFile (Join-Path $output 'LegendsIdleLauncher-win-Setup.exe')
    Remove-Item -LiteralPath $engine
    $manifest = Join-Path $output 'assets.win.json'
    $assets = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    foreach ($asset in $assets) {
        if ($asset.Type -eq 'Installer') { $asset.RelativeFileName = 'LegendsIdleLauncher-win-Setup.exe' }
        if (!(Test-Path -LiteralPath (Join-Path $output $asset.RelativeFileName))) { throw 'Artefato ausente.' }
    }
    [IO.File]::WriteAllText($manifest, (ConvertTo-Json -InputObject @($assets | ForEach-Object { $_ }) -Compress))
    Write-Output "Pacotes locais em $output"
}
finally { Pop-Location }
