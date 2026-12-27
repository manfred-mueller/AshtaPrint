<#
.SYNOPSIS
    Testet und baut AshtaPrint samt Setup nur auf diesem PC, ohne Release.

.DESCRIPTION
    Ruft publish-release.ps1 im Probelauf auf, damit beide Wege dasselbe bauen.
    Ergebnis: ausgabe\publish\AshtaPrint.exe und ausgabe\AshtaPrint-Setup-<Version>.exe

.EXAMPLE
    .\publish-local.ps1
    .\publish-local.ps1 -NoSign     # ohne Signatur
#>

[CmdletBinding()]
param([switch] $NoSign)

& (Join-Path $PSScriptRoot 'publish-release.ps1') -DryRun -NoSign:$NoSign
exit $LASTEXITCODE
