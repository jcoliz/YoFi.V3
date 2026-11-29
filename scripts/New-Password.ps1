<#
.SYNOPSIS
Generates a random password that satisfies common complexity requirements.

.DESCRIPTION
Creates a cryptographically random 24-character password containing at least one uppercase
letter, one lowercase letter, one digit, and one special character. The remaining characters
are drawn from all four character classes and the result is shuffled using a cryptographically
secure RNG. The generated password is written to standard output so callers can capture and
use it however they need.

.EXAMPLE
.\New-Password.ps1
Generates a random password and writes it to standard output.

.EXAMPLE
$password = .\New-Password.ps1
Captures the generated password into a variable for further use.

.NOTES
The password is written only to stdout. No secrets are written to the host or any log stream
by this script; callers are responsible for handling the output securely.

All randomness uses [System.Security.Cryptography.RandomNumberGenerator]::GetInt32 for
cryptographic quality.
#>

[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

try {
    $upperChars   = [char[]]([char]65..[char]90)
    $lowerChars   = [char[]]([char]97..[char]122)
    $digitChars   = [char[]]([char]48..[char]57)
    $specialChars = [char[]]([char]33..[char]47 + [char]58..[char]64 + [char]91..[char]96 + [char]123..[char]126)
    $allChars     = [char[]]($upperChars + $lowerChars + $digitChars + $specialChars)

    function Get-CryptoRandomChar([char[]] $chars) {
        $index = [System.Security.Cryptography.RandomNumberGenerator]::GetInt32($chars.Length)
        return $chars[$index]
    }

    $pwordChars = New-Object System.Collections.Generic.List[char]
    $pwordChars.Add((Get-CryptoRandomChar $upperChars))
    $pwordChars.Add((Get-CryptoRandomChar $lowerChars))
    $pwordChars.Add((Get-CryptoRandomChar $digitChars))
    $pwordChars.Add((Get-CryptoRandomChar $specialChars))

    for ($i = 4; $i -lt 24; $i++) {
        $pwordChars.Add((Get-CryptoRandomChar $allChars))
    }

    # Fisher-Yates shuffle using cryptographic RNG
    $arr = $pwordChars.ToArray()
    for ($i = $arr.Length - 1; $i -gt 0; $i--) {
        $j = [System.Security.Cryptography.RandomNumberGenerator]::GetInt32($i + 1)
        $tmp  = $arr[$i]
        $arr[$i] = $arr[$j]
        $arr[$j] = $tmp
    }

    $pword = -join $arr
    Write-Output $pword
}
catch {
    Write-Error "Failed to generate password: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
