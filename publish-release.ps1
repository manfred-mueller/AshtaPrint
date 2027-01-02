<#
.SYNOPSIS
    Baut AshtaPrint samt Setup und legt das Release auf GitHub an.

.DESCRIPTION
    Aufbau wie bei Wrok: Gebaut wird lokal, das Setup haengt als Asset am
    Release und wird NICHT ins Repository eingecheckt.

    Unterschied zu Wrok: Ohne weitere Angabe entsteht ein ENTWURF. Den sieht nur,
    wer Schreibrecht am Repository hat. Oeffentlich wird das Release erst mit
    -Public oder spaeter mit "gh release edit <Tag> --draft=false".

.NOTES
    Voraussetzungen:
      - .NET SDK 10             winget install --id Microsoft.DotNet.SDK.10
      - Inno Setup, iscc im PATH
      - GitHub CLI, angemeldet  winget install --id GitHub.cli, dann gh auth login
      - signtool aus dem Windows SDK und das Certum-Zertifikat (sonst -NoSign)

    Die Version steht nur an einer Stelle: <Version> in App\App.csproj.
    Das Setup-Skript uebernimmt sie, CHANGELOG.md braucht einen Abschnitt dazu.
    Die Buildnummer zaehlt von selbst die Commits. Sie steht unter "Ueber AshtaPrint"
    und in der Dateiversion, aber nicht im Tag, im Namen des Setups oder bei WinGet.

    Zuerst holt das Skript selbst den neuesten Stand von GitHub (git pull).
    Klappt das nicht, bricht es ab. Ohne Netz oder fuer einen aelteren Stand: -NoPull

.EXAMPLE
    .\publish-release.ps1 -DryRun       # alles bauen, aber kein Release anlegen
    .\publish-release.ps1               # Release als Entwurf, nur fuer dich sichtbar
    .\publish-release.ps1 -Public       # Release sofort oeffentlich
    .\publish-release.ps1 -PreRelease   # sofort oeffentlich, als Vorabversion markiert
#>

[CmdletBinding()]
param(
    [switch] $DryRun,

    # Release sofort veroeffentlichen statt als Entwurf anlegen.
    [switch] $Public,

    # Oeffentliche Vorabversion. GitHub meldet dann "prereleased" statt "released",
    # der WinGet-Workflow laeuft folglich nicht an.
    [switch] $PreRelease,

    # Setup nicht signieren, z. B. wenn die Signaturkarte gerade nicht da ist.
    [switch] $NoSign,

    # Den vorhandenen Stand bauen, ohne vorher von GitHub zu holen.
    [switch] $NoPull
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

# Englische Meldungen von dotnet lassen sich besser nachschlagen.
$env:DOTNET_CLI_UI_LANGUAGE = 'en'

# PowerShell wertet Rueckgabewerte externer Programme nicht als Fehler, macht aber
# in Version 5.1 aus umgeleiteten stderr-Zeilen einen. Deshalb hier die Praeferenz
# kurz herabsetzen und allein den Exit-Code werten.
function Invoke-Tool {
    param([scriptblock] $Command, [string] $ErrorText)

    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'SilentlyContinue'
    & $Command 2>&1 | ForEach-Object { Write-Host "  $_" }
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = $prevEap

    if ($exitCode -ne 0) { throw "$ErrorText (Code $exitCode). Meldungen stehen oben." }
}

# --- Neuesten Stand holen ---------------------------------------------------
if (-not (Get-Command 'git' -ErrorAction SilentlyContinue)) {
    throw "'git' nicht gefunden. Installieren mit:`n  winget install --id Git.Git"
}

if (-not $NoPull) {
    Write-Host 'Hole den neuesten Stand von GitHub...' -ForegroundColor Cyan
    $before = "$(git rev-parse HEAD)".Trim()
    # --ff-only: nie ungefragt etwas zusammenfuehren, im Zweifel abbrechen.
    Invoke-Tool { git pull --ff-only } ("Der neueste Stand liess sich nicht holen, deshalb wird nichts gebaut. " +
        "Den vorhandenen Stand trotzdem bauen: -NoPull. git pull ist fehlgeschlagen")

    if ("$(git rev-parse HEAD)".Trim() -ne $before) {
        # PowerShell hat dieses Skript schon vor dem Holen eingelesen. Neu starten,
        # damit auch Aenderungen am Skript selbst gelten.
        # NoPull kann schon enthalten sein (publish-local.ps1 gibt es immer mit), und
        # PowerShell 5.1 lehnt doppelt angegebene Parameter ab.
        $PSBoundParameters['NoPull'] = $true
        & $PSCommandPath @PSBoundParameters
        exit $LASTEXITCODE
    }
}

# --- 0. Werkzeuge pruefen ---------------------------------------------------
# Frueh statt spaet, damit nichts erst nach der Bauzeit auffaellt.
$tools = @('dotnet', 'iscc')
if (-not $DryRun) { $tools += 'gh' }

foreach ($tool in $tools) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) {
        throw "'$tool' nicht gefunden. Voraussetzungen stehen oben in diesem Skript. " +
              "Nach dem Installieren PowerShell neu starten."
    }
}

# signtool steht oft nicht im PATH, dann die neueste Fassung aus dem Windows SDK.
if (-not $NoSign) {
    $signtool = (Get-Command 'signtool.exe' -ErrorAction SilentlyContinue).Source
    if (-not $signtool) {
        $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\signtool.exe" -ErrorAction SilentlyContinue |
            Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1 -ExpandProperty FullName
    }
    if (-not $signtool) {
        throw "signtool.exe nicht gefunden (Windows SDK). Ohne Signatur bauen: -NoSign"
    }
}

if (-not ((dotnet --list-sdks) -match '^10\.')) {
    throw "Das .NET SDK 10 fehlt. Installieren mit:`n  winget install --id Microsoft.DotNet.SDK.10"
}

if (-not $DryRun) {
    Invoke-Tool { gh auth status } "GitHub CLI ist nicht angemeldet. Bitte 'gh auth login' ausfuehren"
}

# --- AshtaCam suchen --------------------------------------------------------
# AshtaCam hat noch kein eigenes Repository. Welches Paket ins Setup kommt, steht in
# Installer\AshtaCam.txt. Einmal gefunden, liegt eine Kopie unter Pakete (nicht im Repository).
$camInfo = Get-Content 'Installer\AshtaCam.txt' -Raw -Encoding utf8
$camName = [regex]::Match($camInfo, '(?m)^Datei:\s*(\S+)').Groups[1].Value
$camHash = [regex]::Match($camInfo, '(?m)^SHA256:\s*([0-9a-fA-F]{64})').Groups[1].Value
if (-not $camName -or -not $camHash) { throw 'Installer\AshtaCam.txt ist unvollstaendig.' }

$camZip = Join-Path $PSScriptRoot "Pakete\$camName"
$camOrte = @(
    $camZip
    (Join-Path $env:USERPROFILE "Downloads\$camName")
)
$camOrte += Get-PSDrive -PSProvider FileSystem | ForEach-Object { "$($_.Root)3D-Print\$camName" }
$camFund = $camOrte | Where-Object { (Test-Path $_) -and (Get-FileHash $_ -Algorithm SHA256).Hash -eq $camHash } | Select-Object -First 1
if (-not $camFund) {
    throw "Das Paket $camName fehlt oder ist eine andere Fassung. Gesucht wurde hier:`n  " + ($camOrte -join "`n  ")
}
if ($camFund -ne $camZip) {
    New-Item -ItemType Directory -Force 'Pakete' | Out-Null
    Copy-Item $camFund $camZip -Force
}
Write-Host "AshtaCam: $camName" -ForegroundColor Cyan

# --- 1. Version ermitteln ---------------------------------------------------
$project = Get-Content 'App\App.csproj' -Raw -Encoding utf8
$version = [regex]::Match($project, '<Version>(\d+\.\d+\.\d+)</Version>').Groups[1].Value

if ([string]::IsNullOrWhiteSpace($version)) {
    throw 'Version konnte nicht aus App\App.csproj gelesen werden.'
}

$tag   = "v$version"
$exe   = 'ausgabe\publish\AshtaPrint.exe'
$setup = "ausgabe\AshtaPrint-Setup-$version.exe"

Write-Host "Version: $version" -ForegroundColor Cyan
Write-Host "Tag:     $tag"     -ForegroundColor Cyan

$stand = "$(git log -1 '--format=%h vom %cd' '--date=format:%d.%m.%Y %H:%M')".Trim()
if (git status --porcelain) { $stand += ', dazu lokale Aenderungen' }
Write-Host "Stand:   $stand" -ForegroundColor Cyan

# --- 2. CHANGELOG-Abschnitt pruefen -----------------------------------------
# Von "## [0.5.0]" bis zur naechsten "## "-Ueberschrift.
$changelog = Get-Content 'CHANGELOG.md' -Raw -Encoding utf8
$pattern   = '(?ms)^##\s*\[' + [regex]::Escape($version) + '\].*?$(.*?)(?=^##\s|\z)'
$notes     = [regex]::Match($changelog, $pattern).Groups[1].Value.Trim()

if ([string]::IsNullOrWhiteSpace($notes)) {
    $msg = "CHANGELOG.md enthaelt keinen (oder einen leeren) Abschnitt '## [$version]'."
    if ($DryRun) { Write-Host $msg -ForegroundColor Yellow }
    else         { throw "$msg Bitte Eintrag ergaenzen, committen und pushen." }
}

# --- 3. Arbeitsverzeichnis pruefen ------------------------------------------
# Das Release soll genau den Quellcode zeigen, aus dem das Setup gebaut wurde.
if (-not $DryRun) {
    $branch = "$(git rev-parse --abbrev-ref HEAD)".Trim()
    if ($branch -ne 'main') {
        throw "Veroeffentlicht wird nur von 'main' aus, aktuell ist '$branch'."
    }

    $dirty = git status --porcelain
    if ($dirty) {
        $dirty | ForEach-Object { Write-Host "  $_" }
        throw 'Es gibt nicht committete oder neue Dateien. Bitte erst committen oder in .gitignore eintragen.'
    }

    Invoke-Tool { git fetch --quiet origin main } 'git fetch ist fehlgeschlagen'
    $ahead  = [int](git rev-list --count 'origin/main..HEAD')
    $behind = [int](git rev-list --count 'HEAD..origin/main')

    if ($behind -gt 0) {
        throw "Auf GitHub liegen $behind Commit(s), die lokal fehlen. Bitte erst 'git pull' ausfuehren."
    }

    if ($ahead -gt 0) {
        Write-Host "`n$ahead Commit(s) noch nicht gepusht:" -ForegroundColor Yellow
        git log --oneline 'origin/main..HEAD' | ForEach-Object { Write-Host "  $_" }
        $answer = Read-Host "Jetzt 'git push origin main' ausfuehren? [J/n]"
        if ($answer -and $answer -notmatch '^\s*[jJyY]') { throw 'Abgebrochen.' }
        Invoke-Tool { git push origin main } 'git push ist fehlgeschlagen'
    }

    # Ein Entwurf gleicher Version darf spaeter ersetzt werden. Ein oeffentliches
    # Release nicht: Wer es schon geladen hat, haette sonst unter derselben
    # Version eine andere Datei.
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'SilentlyContinue'
    $isDraft = "$(gh release view $tag --json isDraft --jq .isDraft 2>$null)".Trim()
    $ErrorActionPreference = $prevEap

    if ($isDraft -eq 'false') {
        throw "Release $tag ist bereits oeffentlich. Bitte die Version in App\App.csproj erhoehen."
    }
}

# --- 4. Testen und bauen ----------------------------------------------------
if (Test-Path 'ausgabe') { Remove-Item 'ausgabe' -Recurse -Force }

Write-Host "`nTeste..." -ForegroundColor Cyan
Invoke-Tool { dotnet test Tests -c Release } 'Die Tests sind fehlgeschlagen'

Write-Host "`nBaue das Programm..." -ForegroundColor Cyan
Invoke-Tool { dotnet publish App -c Release -o ausgabe\publish } 'dotnet publish ist fehlgeschlagen'

$exeVersion = "$((Get-Item $exe).VersionInfo.FileVersion)"
if (-not $exeVersion.StartsWith("$version.")) {
    throw "Die gebaute Exe meldet Version '$exeVersion', erwartet wurde $version."
}
$build = $exeVersion.Split('.')[-1]
Write-Host "Build:   $build" -ForegroundColor Cyan

# AshtaCam dazulegen. go2rtc haben beide Programme, im Setup genuegt es einmal.
Expand-Archive -Path $camZip -DestinationPath 'ausgabe\AshtaCam-Paket'
$camVon = (Get-ChildItem 'ausgabe\AshtaCam-Paket' -Recurse -Filter 'AshtaCam.exe' | Select-Object -First 1).DirectoryName
if (-not $camVon) { throw "In $camName steckt kein AshtaCam." }
if ((Get-FileHash "$camVon\go2rtc\go2rtc.exe").Hash -ne (Get-FileHash 'ausgabe\publish\go2rtc\go2rtc.exe').Hash) {
    throw 'AshtaCam und AshtaPrint bringen verschiedene Fassungen von go2rtc mit. Sie muessen gleich sein.'
}
New-Item -ItemType Directory -Force 'ausgabe\publish\AshtaCam' | Out-Null
Copy-Item "$camVon\AshtaCam.exe", "$camVon\LICENSE.txt" 'ausgabe\publish\AshtaCam'

Write-Host "`nBaue das Setup..." -ForegroundColor Cyan
$isccArgs = @("/DMyAppVersion=$version")
if (-not $NoSign) {
    # Inno Setup signiert damit Programm, Deinstallation und Setup.
    # $q steht bei Inno fuer ein Anfuehrungszeichen, $f fuer die Datei.
    $isccArgs += '/DSignieren'
    $isccArgs += '/SAshtaPrint=$q' + $signtool + '$q sign /a /n $qOpen Source Developer Manfred Mueller$q ' +
                 '/t http://time.certum.pl/ /fd sha256 /v $f'
}
Invoke-Tool { iscc @isccArgs 'Installer\InstallScript.iss' } 'iscc ist fehlgeschlagen'

if (-not (Test-Path $setup)) { throw "iscc lief durch, aber das Setup fehlt: $setup" }

$size = [math]::Round((Get-Item $setup).Length / 1MB, 1)
Write-Host "`nSetup erstellt: $setup ($size MB), Version $version (Build $build)" -ForegroundColor Green

if ($DryRun) {
    Write-Host '-DryRun: Release wird nicht angelegt.' -ForegroundColor Yellow
    exit 0
}

# --- 5. Release anlegen -----------------------------------------------------
if ($isDraft -eq 'true') {
    Write-Host "`nEntwurf $tag existiert bereits und wird ersetzt." -ForegroundColor Yellow
    Invoke-Tool { gh release delete $tag --yes } 'Der alte Entwurf liess sich nicht loeschen'
}

$notesFile = [System.IO.Path]::GetTempFileName()
# Ohne BOM schreiben, das "-Encoding utf8" von PowerShell 5.1 setzt eines.
[System.IO.File]::WriteAllText($notesFile, $notes)

$commit = "$(git rev-parse HEAD)".Trim()
$ghArgs = @('release', 'create', $tag, $setup, '--title', "AshtaPrint $tag",
            '--notes-file', $notesFile, '--target', $commit)

if     ($PreRelease)  { $ghArgs += '--prerelease' }
elseif (-not $Public) { $ghArgs += '--draft' }

try     { Invoke-Tool { gh @ghArgs } 'gh release create ist fehlgeschlagen' }
finally { Remove-Item $notesFile -Force -ErrorAction SilentlyContinue }

if ($Public -or $PreRelease) {
    Write-Host "`nFertig. $tag ist oeffentlich." -ForegroundColor Green
}
else {
    Write-Host "`nFertig. $tag ist ein Entwurf, den nur du siehst." -ForegroundColor Green
    Write-Host 'Spaeter oeffentlich machen:'
    Write-Host "  gh release edit $tag --draft=false"
}
