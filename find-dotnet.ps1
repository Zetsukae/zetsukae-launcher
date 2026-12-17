# Finds the .NET 10 SDK: DOTNET_ROOT, then a tools\dotnet-10 folder nearby, then the installed one.
function Find-Dotnet {
    $folders = @($env:DOTNET_ROOT, (Join-Path $PSScriptRoot '..\tools\dotnet-10'), (Join-Path $PSScriptRoot '..\..\tools\dotnet-10'))
    $system = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($system) { $folders += Split-Path $system.Source }

    foreach ($folder in $folders) {
        if (-not $folder -or -not (Test-Path (Join-Path $folder 'sdk'))) { continue }
        if (Get-ChildItem (Join-Path $folder 'sdk') -Directory | Where-Object { $_.Name -match '^1\d\.' }) {
            $folder = (Resolve-Path $folder).Path
            $env:DOTNET_ROOT = $folder
            $env:DOTNET_NOLOGO = '1'
            $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
            $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
            $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
            return (Get-ChildItem $folder -Filter 'dotnet*' -File | Select-Object -First 1).FullName
        }
    }
    throw 'The .NET 10 SDK was not found. Set DOTNET_ROOT to the folder it is in.'
}
