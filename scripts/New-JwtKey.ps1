<#
.SYNOPSIS
Generates a cryptographically secure JWT signing key.

.DESCRIPTION
This script generates a 256-bit (32 bytes) cryptographically secure random key
suitable for JWT signing. The key is base64-encoded and output to the console.
This key should be stored securely in parameters.secrets.json or Azure Pipelines
secret variables.

.EXAMPLE
.\New-JwtKey.ps1
Generates and displays a new JWT signing key.

.EXAMPLE
$key = .\New-JwtKey.ps1
Write-Host "Generated key: $key"
Captures the generated key in a variable for further use.

.OUTPUTS
A base64-encoded 256-bit random key suitable for JWT signing.

.NOTES
The key is generated using .NET's RandomNumberGenerator class which provides
cryptographically secure random values. Store the output securely and never
commit it to source control.
#>

[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

try {
    Write-Host "Generating JWT signing key..." -ForegroundColor Cyan
    
    # Generate cryptographically secure 256-bit (32 bytes) random key
    $keyBytes = New-Object byte[] 32
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($keyBytes)
    $jwtKey = [Convert]::ToBase64String($keyBytes)
    
    Write-Host ""
    Write-Host "JWT Signing Key:" -ForegroundColor Green
    Write-Output $jwtKey
    Write-Host ""
    Write-Host "IMPORTANT: Store this key securely!" -ForegroundColor Yellow
    Write-Host "  - Add to parameters.secrets.json for local deployments" -ForegroundColor Yellow
    Write-Host "  - Add to Azure Pipelines Secure Files library for CI/CD" -ForegroundColor Yellow
    Write-Host "  - Never commit to source control" -ForegroundColor Yellow
    Write-Host ""
}
catch {
    Write-Error "Failed to generate JWT key: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
