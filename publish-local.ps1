<#
.SYNOPSIS
    Testet und baut AshtaPrint samt Setup nur auf diesem PC, ohne Release.

.DESCRIPTION
    Ruft publish-release.ps1 im Probelauf auf, damit beide Wege dasselbe bauen.
    Das holt auch zuerst den neuesten Stand von GitHub.
    Ergebnis: ausgabe\publish\AshtaPrint.exe und ausgabe\AshtaPrint-Setup-<Version>.exe

.EXAMPLE
    .\publish-local.ps1
    .\publish-local.ps1 -NoSign     # ohne Signatur
    .\publish-local.ps1 -NoPull     # vorhandenen Stand bauen, ohne git pull
#>

[CmdletBinding()]
param([switch] $NoSign, [switch] $NoPull)

& (Join-Path $PSScriptRoot 'publish-release.ps1') -DryRun -NoSign:$NoSign -NoPull:$NoPull
exit $LASTEXITCODE
