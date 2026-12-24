<#
Builds the single-file launcher for Windows and Linux, plus ZetsukaeLauncherSetup.exe.

  .\publish.ps1                          no server set, the launcher shows no games
  .\publish.ps1 -Service service.json    with a server, see service.example.json
#>
param(
    [string]$Service,
    [string]$Out = (Join-Path $PSScriptRoot 'build')
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'find-dotnet.ps1')
$dotnet = Find-Dotnet

$empty = -not $Service
if ($empty) { $Service = Join-Path $PSScriptRoot 'service.example.json' }
$Service = (Resolve-Path $Service).Path

foreach ($system in 'win-x64', 'linux-x64') {
    & $dotnet publish (Join-Path $PSScriptRoot 'src\App\Zetsukae.Launcher.csproj') -c Release -r $system `
        --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        "-p:ServiceFile=$Service" "-p:AllowTestService=$($empty.ToString().ToLower())" `
        -o (Join-Path $Out $system)
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
# Same exe: it acts as the installer when its name ends in Setup.exe.
Copy-Item (Join-Path $Out 'win-x64\ZetsukaeLauncher.exe') (Join-Path $Out 'ZetsukaeLauncherSetup.exe') -Force
Get-ChildItem $Out -Recurse -File | ForEach-Object { '{0,8:N1} MB  {1}' -f ($_.Length / 1MB), $_.FullName }
