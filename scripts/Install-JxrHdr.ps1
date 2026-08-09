[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$PackagePath,
    [string]$CertificatePath
)

$ErrorActionPreference = 'Stop'

function Resolve-ReleaseFile {
    param(
        [string]$ExplicitPath,
        [string]$Filter,
        [string]$Description
    )

    if ($ExplicitPath) {
        $resolved = Resolve-Path -LiteralPath $ExplicitPath -ErrorAction Stop
        return $resolved.Path
    }

    $matches = @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter $Filter)
    if ($matches.Count -ne 1) {
        throw "Expected exactly one $Description ($Filter) in $PSScriptRoot; found $($matches.Count)."
    }

    return $matches[0].FullName
}

$package = Resolve-ReleaseFile -ExplicitPath $PackagePath -Filter 'JxrHdr-*-x64.msix' -Description 'MSIX package'
$certificate = Resolve-ReleaseFile -ExplicitPath $CertificatePath -Filter 'JxrHdr-*-x64.cer' -Description 'signing certificate'

Write-Host "Trusting the release certificate: $certificate"
$cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($certificate)
$store = [System.Security.Cryptography.X509Certificates.X509Store]::new('TrustedPeople', 'CurrentUser')
$store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
try {
    $existing = $store.Certificates | Where-Object Thumbprint -eq $cert.Thumbprint
    if (-not $existing -and $PSCmdlet.ShouldProcess('Cert:\CurrentUser\TrustedPeople', "Trust certificate $($cert.Subject)")) {
        $store.Add($cert)
    }
}
finally {
    $store.Close()
}

Write-Host "Installing: $package"
if ($PSCmdlet.ShouldProcess($package, 'Install JXR HDR')) {
    Add-AppxPackage -Path $package
    Write-Host 'JXR HDR is installed. Launch it from the Start menu.' -ForegroundColor Green
}
