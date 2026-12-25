[CmdletBinding()]
param(
    [string]$Dll = "C:\Program Files (x86)\Microsoft\Edge\Application\151.0.4129.93\msedge.dll"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if (-not (Test-Path -LiteralPath $Dll)) {
    throw "DLL not found: $Dll"
}

$env:EDGE_PATCHER_REAL_DLL = (Resolve-Path -LiteralPath $Dll).Path
Push-Location $root
try {
    & dotnet test ".\EdgeExtensionPatcher.Tests\EdgeExtensionPatcher.Tests.csproj" -c Release --filter "FullyQualifiedName~RealDll"
    if ($LASTEXITCODE -ne 0) {
        throw "Real DLL verification failed."
    }
}
finally {
    Pop-Location
}
