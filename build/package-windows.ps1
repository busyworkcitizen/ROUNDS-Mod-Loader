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

    # Start the finished app: it opens its window, makes a zip of a test mod, drops it and puts it in
    # (src/RoundsModLoader/SmokeTest.cs), then closes by itself.
    $log = Join-Path $work "smoke-test.txt"
    $app = Start-Process $exe -ArgumentList "--smoke-test" -RedirectStandardOutput $log -PassThru
    $null = $app.Handle # so ExitCode is known after it ends
    if (-not $app.WaitForExit(90000)) { $app.Kill(); throw "The app didn't close by itself within 90 seconds" }
    Get-Content $log
    if ($app.ExitCode -ne 0) { throw "The app failed its smoke test (exit code $($app.ExitCode))" }

    "Made $exe ({0:0.0} MB)" -f ((Get-Item $exe).Length / 1MB)
}
finally {
    if (Test-Path $work) { Remove-Item -Recurse -Force $work }
}
