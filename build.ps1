<#
.SYNOPSIS
    Local build-and-test script (offline once packages are in the NuGet cache).
.EXAMPLE
    ./build.ps1
    ./build.ps1 -Configuration Release
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

function Invoke-Step([string] $Name, [scriptblock] $Command) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$Name failed with exit code $LASTEXITCODE." }
}

Invoke-Step 'SDK version' { dotnet --version }
Invoke-Step 'Restore tools' { dotnet tool restore }
Invoke-Step 'Restore' { dotnet restore InventorySystem.slnx }
Invoke-Step 'Build' { dotnet build InventorySystem.slnx --no-restore --configuration $Configuration }
# Microsoft.Testing.Platform runner (selected in global.json).
Invoke-Step 'Test' { dotnet test --solution InventorySystem.slnx --no-build --configuration $Configuration }

Write-Host 'Build and tests succeeded.' -ForegroundColor Green
