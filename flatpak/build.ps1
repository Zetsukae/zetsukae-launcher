<#
Builds the signed Flatpak into the website's flatpak\ folder and build\ZetsukaeLauncher.flatpak.
It goes live when the website is pushed.

Needs WSL with flatpak, flatpak-builder and the flathub remote.
Keep a backup of the signing key (-Key), never in a repository. Updates signed with another key are rejected.
#>
param(
    [Parameter(Mandatory)][string]$Service,
    [string]$Linux = 'Ubuntu',
    [string]$Runtime = '26.08',
    [string]$Site = (Join-Path $env:USERPROFILE 'Documents\github\zetsukae.com'),
    [string]$Key = (Join-Path $env:USERPROFILE '.zetsukae\flatpak-signing-key.asc')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (-not (Test-Path $Key)) { throw "The signing key is not at $Key. Put the copy of it back; do not make a new one." }
if (-not (Test-Path (Join-Path $Site 'launcher.html'))) { throw "The website is not at $Site." }
. (Join-Path $root 'find-dotnet.ps1')
$dotnet = Find-Dotnet
$stage = Join-Path $root 'build\flatpak'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
$files = New-Item -ItemType Directory -Force (Join-Path $stage 'files')

# No single file here, it would unpack itself on every start.
& $dotnet publish (Join-Path $root 'src\App\Zetsukae.Launcher.csproj') -c Release -r linux-x64 --self-contained true `
    -p:PublishSingleFile=false -p:DebugType=none -p:DebugSymbols=false `
    "-p:ServiceFile=$((Resolve-Path $Service).Path)" -o (Join-Path $files 'program')
if ($LASTEXITCODE) { exit $LASTEXITCODE }

$version = ([xml](Get-Content (Join-Path $root 'src\App\Zetsukae.Launcher.csproj'))).Project.PropertyGroup.Version | Where-Object { $_ }
function Copy-Text($name, $to) {
    $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $name)).Replace("`r`n", "`n")
    $text = $text.Replace('@VERSION@', "$version").Replace('@DATE@', (Get-Date -Format 'yyyy-MM-dd')).Replace('@RUNTIME@', $Runtime)
    [IO.File]::WriteAllText((Join-Path $to $name), $text)
}
Copy-Text 'com.zetsukae.Launcher.yml' $stage
Copy-Text 'build.sh' $stage
'zetsukae-launcher.sh', 'com.zetsukae.Launcher.desktop', 'com.zetsukae.Launcher.metainfo.xml' | ForEach-Object { Copy-Text $_ $files }

Add-Type -AssemblyName System.Drawing
$icon = [Drawing.Image]::FromFile((Join-Path $root 'src\App\Assets\icon.png'))
foreach ($size in 256, 128) {
    $small = New-Object Drawing.Bitmap $size, $size
    $pen = [Drawing.Graphics]::FromImage($small)
    $pen.InterpolationMode = 'HighQualityBicubic'
    $pen.DrawImage($icon, 0, 0, $size, $size)
    $small.Save((Join-Path $files "icon-$size.png"), [Drawing.Imaging.ImageFormat]::Png)
    $pen.Dispose(); $small.Dispose()
}
$icon.Dispose()

function In-Linux($path) { '/mnt/' + $path.Substring(0, 1).ToLower() + $path.Substring(2).Replace('\', '/') }
$inLinux = In-Linux $stage
& wsl.exe -d $Linux -- bash "$inLinux/build.sh" "$inLinux" "$(In-Linux $Site)/flatpak" "$(In-Linux $Key)"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Move-Item (Join-Path $stage 'ZetsukaeLauncher.flatpak') (Join-Path $root 'build\ZetsukaeLauncher.flatpak') -Force
Get-Item (Join-Path $root 'build\ZetsukaeLauncher.flatpak') | ForEach-Object { '{0,8:N1} MB  {1}' -f ($_.Length / 1MB), $_.FullName }
