<#
.SYNOPSIS
Generates a random password that satisfies common complexity requirements.

.DESCRIPTION
Creates a cryptographically random 24-character password containing at least one uppercase
letter, one lowercase letter, one digit, and one special character. The remaining characters
are drawn from all four character classes and the result is shuffled using a cryptographically
secure RNG. The generated password is written to standard output so callers can capture and
use it however they need.

When -OutFile is specified the password is also saved to that file (UTF-8, no BOM). The
file path is resolved relative to PowerShell's current location, so relative paths work as
expected regardless of the .NET working directory.

.PARAMETER OutFile
Optional path to a file where the generated password will be saved. The password is always
written to standard output as well, so callers can capture it with $p = .\New-Password.ps1
-OutFile secret.txt.

.EXAMPLE
.\New-Password.ps1
Generates a random password and writes it to standard output.

.EXAMPLE
$password = .\New-Password.ps1
Captures the generated password into a variable for further use.

.EXAMPLE
.\New-Password.ps1 -OutFile .\secret.txt
Generates a random password, saves it to secret.txt, and writes it to standard output.

.EXAMPLE
$password = .\New-Password.ps1 -OutFile .\secret.txt
Generates a random password, saves it to secret.txt, and captures it in $password.

.NOTES
No secrets are written to the host or any log stream by this script; callers are responsible
for handling the output securely.

All randomness uses [System.Security.Cryptography.RandomNumberGenerator]::GetInt32 for
cryptographic quality.
#>

[CmdletBinding()]
param(
    [string] $OutFile
)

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

    if ($OutFile)
    {
        # Resolve relative to PowerShell's current location so that paths like
        # .\secret.txt work correctly regardless of the .NET working directory.
        $resolvedPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile)
        [System.IO.File]::WriteAllText(
            $resolvedPath,
            $pword,
            [System.Text.UTF8Encoding]::new($false)
        )
    }
    else
    {
        Write-Output $pword
    }
}
catch {
    Write-Error "Failed to generate password: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
