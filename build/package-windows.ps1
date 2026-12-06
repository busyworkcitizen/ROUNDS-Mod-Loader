# Makes ROUNDS-Mod-Loader-Windows.exe: one file with everything in it, nothing to install.
#   build/package-windows.ps1 -Out dist [-Dotnet path\to\dotnet.exe]
param(
    [string]$Out = "dist",
    [string]$Dotnet = "dotnet"
)
$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "src/RoundsModLoader/RoundsModLoader.csproj"
$work = Join-Path ([IO.Path]::GetTempPath()) ("rounds-mod-loader-" + [guid]::NewGuid())

try {
    & $Dotnet publish $project -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=none -o $work
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

    New-Item -ItemType Directory -Force $Out | Out-Null
    $exe = Join-Path $Out "ROUNDS-Mod-Loader-Windows.exe"
    Copy-Item (Join-Path $work "RoundsModLoader.exe") $exe -Force
    "Made $exe ({0:0.0} MB)" -f ((Get-Item $exe).Length / 1MB)
}
finally {
    if (Test-Path $work) { Remove-Item -Recurse -Force $work }
}
