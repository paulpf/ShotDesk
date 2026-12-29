#requires -Version 5.1
<#
.SYNOPSIS
    Baut, testet und verpackt ShotDesk vollständig reproduzierbar.

.DESCRIPTION
    Führt nacheinander aus:
      1. Voraussetzungen prüfen (Windows, .NET SDK)
      2. Restore und Build der gesamten Solution (Release)
      3. Verifikationssuite ausführen (bricht bei Fehlern ab)
      4. Self-Contained-Single-File-Publish nach artifacts\publish\win-x64
      5. Optional: Inno-Setup-Installer nach artifacts\installer erstellen

    Der Installer wird nur erzeugt, wenn ISCC.exe gefunden wird. Fehlt Inno Setup,
    läuft der Build trotzdem erfolgreich durch und gibt einen Hinweis aus, sofern
    nicht -SkipInstaller angegeben wurde. Mit -RequireInstaller wird ein fehlendes
    ISCC.exe als Fehler behandelt.

.PARAMETER Configuration
    Build-Konfiguration (Standard: Release).

.PARAMETER Version
    Produktversion für Publish und Installer (Standard: 0.2.0).

.PARAMETER SkipTests
    Überspringt die Verifikationssuite (nicht empfohlen).

.PARAMETER SkipInstaller
    Erstellt keinen Installer, auch wenn Inno Setup verfügbar ist.

.PARAMETER RequireInstaller
    Bricht ab, wenn Inno Setup nicht gefunden wird.

.EXAMPLE
    .\build.ps1

.EXAMPLE
    .\build.ps1 -SkipInstaller -Configuration Debug
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [ValidatePattern('^\d+\.\d+\.\d+([.-][0-9A-Za-z.-]+)?$')]
    [string]$Version = '0.2.0',

    [switch]$SkipTests,

    [switch]$SkipInstaller,

    [switch]$RequireInstaller
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$solution = Join-Path $root 'ShotDesk.sln'
$appProject = Join-Path $root 'src\ShotDesk.App\ShotDesk.App.csproj'
$verificationProject = Join-Path $root 'tests\ShotDesk.Verification\ShotDesk.Verification.csproj'
$publishDirectory = Join-Path $root 'artifacts\publish\win-x64'
$verificationDirectory = Join-Path $root 'artifacts\verification'
$installerScript = Join-Path $root 'installer\ShotDesk.iss'
$installerOutputDirectory = Join-Path $root 'artifacts\installer'

function Write-Step {
    param([string]$Message)
    Write-Host ''
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Write-Note {
    param([string]$Message)
    Write-Host "    $Message"
}

function Assert-LastExitCode {
    param([string]$Description)
    if ($LASTEXITCODE -ne 0) {
        throw "$Description ist fehlgeschlagen (Exitcode $LASTEXITCODE)."
    }
}

function Invoke-Native {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [Parameter(Mandatory = $true)][string]$Description
    )

    Write-Note "$FilePath $($Arguments -join ' ')"

    # Native Werkzeuge melden Details häufig über stderr. Mit ErrorActionPreference=Stop
    # würde PowerShell 5.1 solche Zeilen fälschlich als Abbruch werten; maßgeblich ist
    # deshalb der Exitcode.
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $FilePath @Arguments
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorAction
    }

    if ($exitCode -ne 0) {
        throw "$Description ist fehlgeschlagen (Exitcode $exitCode)."
    }
}

# ---------------------------------------------------------------------------
# 1. Voraussetzungen
# ---------------------------------------------------------------------------
Write-Step 'Voraussetzungen prüfen'

if ([System.Environment]::OSVersion.Platform -ne [System.PlatformID]::Win32NT) {
    throw 'ShotDesk wird ausschließlich auf Windows gebaut.'
}

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    throw '.NET SDK wurde nicht gefunden. Bitte .NET 10 SDK installieren: https://dotnet.microsoft.com/download'
}

$sdkVersion = (& dotnet --version).Trim()
Assert-LastExitCode 'Ermitteln der .NET-SDK-Version'
Write-Note "Windows : $([System.Environment]::OSVersion.VersionString)"
Write-Note ".NET SDK: $sdkVersion"
Write-Note "Konfiguration: $Configuration, Version: $Version"

if ($sdkVersion -notmatch '^10\.') {
    throw "Für ShotDesk 0.2 wird das .NET 10 SDK benötigt (gefunden: $sdkVersion)."
}

if (-not (Test-Path -LiteralPath $solution)) {
    throw "Solution nicht gefunden: $solution"
}

$startedAt = Get-Date

# ---------------------------------------------------------------------------
# 2. Restore und Build
# ---------------------------------------------------------------------------
Write-Step 'Paketabhängigkeiten wiederherstellen'
Invoke-Native -FilePath 'dotnet' -Arguments @('restore', $solution, '--nologo') -Description 'dotnet restore'

Write-Step "Solution bauen ($Configuration)"
Invoke-Native -FilePath 'dotnet' -Arguments @('build', $solution, '-c', $Configuration, '--no-restore', '--nologo') -Description 'dotnet build'

# ---------------------------------------------------------------------------
# 3. Verifikation
# ---------------------------------------------------------------------------
if ($SkipTests) {
    Write-Step 'Verifikation übersprungen (-SkipTests)'
}
else {
    Write-Step 'Verifikation ausführen'
    New-Item -ItemType Directory -Path $verificationDirectory -Force | Out-Null
    $logPath = Join-Path $verificationDirectory 'log.txt'

    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & dotnet run --project $verificationProject -c $Configuration --no-build -- --output $verificationDirectory 2>&1 |
            Tee-Object -FilePath $logPath | ForEach-Object { Write-Host $_ }
        $verificationExit = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorAction
    }

    if ($verificationExit -ne 0) {
        throw "Verifikationssuite ist fehlgeschlagen (Exitcode $verificationExit)."
    }

    $summaryLine = Select-String -LiteralPath $logPath -Pattern '^Ergebnis:' | Select-Object -Last 1
    if ($summaryLine) {
        Write-Note $summaryLine.Line
    }
}

# ---------------------------------------------------------------------------
# 4. Publish (self-contained, single file)
# ---------------------------------------------------------------------------
Write-Step "Anwendung veröffentlichen nach $publishDirectory"
if (Test-Path -LiteralPath $publishDirectory) {
    Remove-Item -LiteralPath $publishDirectory -Recurse -Force
}

$publishArguments = @(
    'publish', $appProject,
    '-c', $Configuration,
    '-r', 'win-x64',
    '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    ('-p:Version=' + $Version),
    '--nologo',
    '-o', $publishDirectory
)
Invoke-Native -FilePath 'dotnet' -Arguments $publishArguments -Description 'dotnet publish'

$publishedExe = Join-Path $publishDirectory 'ShotDesk.exe'
if (-not (Test-Path -LiteralPath $publishedExe)) {
    throw "Die veröffentlichte Anwendung wurde nicht gefunden: $publishedExe"
}

$exeInfo = Get-Item -LiteralPath $publishedExe
Write-Note ("ShotDesk.exe: {0:N1} MB" -f ($exeInfo.Length / 1MB))

# ---------------------------------------------------------------------------
# 5. Installer (Inno Setup, optional)
# ---------------------------------------------------------------------------
if ($SkipInstaller) {
    Write-Step 'Installer übersprungen (-SkipInstaller)'
}
else {
    Write-Step 'Installer erstellen (Inno Setup)'

    $isccCommand = Get-Command iscc -ErrorAction SilentlyContinue
    $isccCandidates = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    )
    $iscc = $null
    if ($isccCommand) {
        $iscc = $isccCommand.Source
    }
    else {
        foreach ($candidate in $isccCandidates) {
            if ($candidate -and (Test-Path -LiteralPath $candidate)) {
                $iscc = $candidate
                break
            }
        }
    }

    if (-not $iscc) {
        $message = 'Inno Setup (ISCC.exe) wurde nicht gefunden. Der Installer wurde nicht erstellt. ' +
                   'Installation z. B.: winget install --id JRSoftware.InnoSetup --exact --silent'
        if ($RequireInstaller) {
            throw $message
        }

        Write-Warning $message
    }
    else {
        New-Item -ItemType Directory -Path $installerOutputDirectory -Force | Out-Null
        $installerArguments = @("/DAppVersion=$Version", $installerScript)
        Invoke-Native -FilePath $iscc -Arguments $installerArguments -Description 'Inno Setup (ISCC)'

        $setupExe = Join-Path $installerOutputDirectory "ShotDesk-Setup-$Version.exe"
        if (-not (Test-Path -LiteralPath $setupExe)) {
            throw "Der Installer wurde nicht erzeugt: $setupExe"
        }

        $setupInfo = Get-Item -LiteralPath $setupExe
        Write-Note ("Installer: {0} ({1:N1} MB)" -f $setupInfo.FullName, ($setupInfo.Length / 1MB))
    }
}

$duration = (Get-Date) - $startedAt
Write-Host ''
Write-Host ("Fertig in {0:N1} Sekunden." -f $duration.TotalSeconds) -ForegroundColor Green
Write-Host "Publish-Ordner : $publishDirectory"
if (Test-Path -LiteralPath (Join-Path $installerOutputDirectory "ShotDesk-Setup-$Version.exe")) {
    Write-Host "Installer      : $(Join-Path $installerOutputDirectory "ShotDesk-Setup-$Version.exe")"
}
