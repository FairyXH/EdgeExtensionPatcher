[CmdletBinding()]
param(
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$solution = Join-Path $root "EdgeExtensionPatcher.slnx"
$project = Join-Path $root "EdgeExtensionPatcher\EdgeExtensionPatcher.csproj"
$dist = Join-Path $root "dist"

Push-Location $root
try {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw "dotnet was not found in PATH."
    }

    if (-not $SkipTests) {
        & dotnet test $solution -c Release
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet test failed."
        }
    }

    if (Test-Path -LiteralPath $dist) {
        Remove-Item -LiteralPath $dist -Recurse -Force
    }

    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    & dotnet publish $project `
        -c Release `
        -r win-x64 `
        --self-contained false `
        -p:PublishSingleFile=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $dist
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed."
    }

    $exe = Join-Path $dist "EdgeExtensionPatcher.exe"
    if (-not (Test-Path -LiteralPath $exe)) {
        throw "Published executable not found: $exe"
    }

    $file = Get-Item -LiteralPath $exe
    Write-Host ("Published: {0} ({1:N0} bytes)" -f $file.FullName, $file.Length)
}
finally {
    Pop-Location
}
