# Richtet das Android-SDK ohne den grafischen Assistenten von Android Studio ein:
# Kommandozeilen-Tools von Google laden, Lizenzen annehmen, Plattform und platform-tools
# installieren und mobile/android/local.properties schreiben. Danach baut `npm run apk`.
#
# Aufruf (PowerShell, im Ordner mobile):  .\scripts\setup-android-sdk.ps1

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$studioJbr = 'C:\Program Files\Android\Android Studio\jbr'
if (-not (Test-Path "$studioJbr\bin\java.exe")) {
    throw "Android Studio nicht gefunden ($studioJbr). Erst Android Studio installieren."
}
$env:JAVA_HOME = $studioJbr

$sdk = Join-Path $env:LOCALAPPDATA 'Android\Sdk'
$sdkManager = Join-Path $sdk 'cmdline-tools\latest\bin\sdkmanager.bat'

if (-not (Test-Path $sdkManager)) {
    Write-Host 'Lade die Android-Kommandozeilen-Tools von dl.google.com ...'
    $repoBase = 'https://dl.google.com/android/repository/'
    [xml]$repo = (Invoke-WebRequest -UseBasicParsing "${repoBase}repository2-3.xml").Content
    $package = $repo.SelectNodes('//remotePackage') | Where-Object { $_.path -eq 'cmdline-tools;latest' } | Select-Object -First 1
    $archive = $package.archives.archive | Where-Object { $_.'host-os' -eq 'windows' } | Select-Object -First 1
    if (-not $archive) { throw 'Kommandozeilen-Tools für Windows nicht im Google-Verzeichnis gefunden.' }

    $zip = Join-Path $env:TEMP 'android-cmdline-tools.zip'
    $extract = Join-Path $env:TEMP 'android-cmdline-tools'
    Invoke-WebRequest -UseBasicParsing ($repoBase + $archive.complete.url) -OutFile $zip

    $hash = (Get-FileHash $zip -Algorithm SHA1).Hash.ToLowerInvariant()
    if ($hash -ne $archive.complete.checksum.'#text'.ToLowerInvariant()) {
        throw 'Prüfsumme der heruntergeladenen Kommandozeilen-Tools stimmt nicht.'
    }

    if (Test-Path $extract) { Remove-Item $extract -Recurse -Force }
    Expand-Archive $zip -DestinationPath $extract
    New-Item -ItemType Directory -Force (Join-Path $sdk 'cmdline-tools') | Out-Null
    $target = Join-Path $sdk 'cmdline-tools\latest'
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Move-Item (Join-Path $extract 'cmdline-tools') $target
    Remove-Item $zip, $extract -Recurse -Force
}

Write-Host 'Nehme die Android-SDK-Lizenzen an ...'
$answers = ('y' + [Environment]::NewLine) * 30
$answers | & $sdkManager --sdk_root="$sdk" --licenses | Out-Null

Write-Host 'Installiere platform-tools und Android-Plattform 37 ...'
& $sdkManager --sdk_root="$sdk" 'platform-tools' 'platforms;android-37'
if ($LASTEXITCODE -ne 0) { throw 'sdkmanager ist fehlgeschlagen.' }

# Gradle findet das SDK über local.properties (steht in .gitignore).
$localProperties = Join-Path $PSScriptRoot '..\android\local.properties'
'sdk.dir=' + ($sdk -replace '\\', '\\') | Set-Content -Encoding ascii $localProperties

Write-Host ''
Write-Host "Fertig. SDK: $sdk"
Write-Host 'APK bauen: $env:JAVA_HOME = "C:\Program Files\Android\Android Studio\jbr"; npm run apk'
