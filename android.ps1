<#
Builds the launcher for Android phones: build\android\ZetsukaeLauncher.apk

  .\android.ps1                                             no server set, signed with a test key
  .\android.ps1 -Service service.json                       with a server, signed with a test key
  ... -Keystore launcher.keystore -Password password.txt    signed for release, the file holds the key's password

Android only updates an app signed with the same key, so a release key has to be kept.
Needs the android workload (dotnet workload install android), the Android SDK and Java 17 or newer.
#>
param(
    [string]$Service,
    [string]$Keystore,
    [string]$Password,
    [string]$Alias = 'launcher',
    [string]$Abi = 'android-arm64',
    [string]$Sdk = (Join-Path $PSScriptRoot '..\tools\android-sdk'),
    [string]$Jdk = (Join-Path $PSScriptRoot '..\tools\jdk'),
    [string]$Out = (Join-Path $PSScriptRoot 'build\android')
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'find-dotnet.ps1')
$dotnet = Find-Dotnet
if (-not $Service) { $Service = Join-Path $PSScriptRoot 'service.example.json' }

$options = @("-p:ServiceFile=$((Resolve-Path $Service).Path)", "-p:AndroidSdkDirectory=$((Resolve-Path $Sdk).Path)",
    "-p:JavaSdkDirectory=$((Resolve-Path $Jdk).Path)", "-p:RuntimeIdentifier=$Abi")
if ($Keystore) {
    # Through the environment, so it is in no command line or log.
    $env:LAUNCHER_KEY_PASSWORD = (Get-Content (Resolve-Path $Password).Path -TotalCount 1).Trim()
    $options += '-p:AndroidKeyStore=true', "-p:AndroidSigningKeyStore=$((Resolve-Path $Keystore).Path)", "-p:AndroidSigningKeyAlias=$Alias",
        '-p:AndroidSigningStorePass=env:LAUNCHER_KEY_PASSWORD', '-p:AndroidSigningKeyPass=env:LAUNCHER_KEY_PASSWORD'
}
& $dotnet publish (Join-Path $PSScriptRoot 'src\Android\Zetsukae.Launcher.Android.csproj') -c Release @options
$failed = $LASTEXITCODE
$env:LAUNCHER_KEY_PASSWORD = $null
if ($failed) { exit $failed }
$made = Join-Path $PSScriptRoot "src\Android\bin\Release\net10.0-android\$Abi\publish\com.zetsukae.launcher-Signed.apk"
# Phones refuse a file that is not signed.
$tools = Get-ChildItem (Join-Path $Sdk 'build-tools') -Directory | Sort-Object { [version]$_.Name } | Select-Object -Last 1
$env:JAVA_HOME = (Resolve-Path $Jdk).Path
& (Join-Path $tools.FullName 'apksigner.bat') verify $made
if ($LASTEXITCODE) { throw 'The .apk is not signed properly. Delete src\Android\bin and src\Android\obj, then build again.' }
New-Item -ItemType Directory -Force $Out | Out-Null
Copy-Item $made (Join-Path $Out 'ZetsukaeLauncher.apk') -Force
Get-Item (Join-Path $Out 'ZetsukaeLauncher.apk') | ForEach-Object { '{0:N1} MB  {1}' -f ($_.Length / 1MB), $_.FullName }
