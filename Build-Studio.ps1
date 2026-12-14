param(
    [string]$Destination = (Join-Path $PSScriptRoot 'artifacts\Anya-Studio'),
    [string]$ModelZip
)
$ErrorActionPreference = 'Stop'
$Destination = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $Destination) { throw "Choose an empty, new destination: $Destination" }
$project = Join-Path $PSScriptRoot 'src\AnyaAssistant.Desktop'
$cli = Join-Path $PSScriptRoot 'src\AnyaAssistant.Cli'
function Publish-AnyaHost($ProjectPath, $Folder) {
    dotnet publish $ProjectPath -o $Folder -c Release --no-self-contained -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
}
$cache = Join-Path $PSScriptRoot 'artifacts'
New-Item -ItemType Directory -Force -Path $cache | Out-Null
if (!$ModelZip) {
    $ModelZip = Join-Path $cache 'vosk-model-small-ru-0.22.zip'
    if (!(Test-Path -LiteralPath $ModelZip)) {
        Invoke-WebRequest -Uri 'https://alphacephei.com/vosk/models/vosk-model-small-ru-0.22.zip' -OutFile $ModelZip
    }
}
if ((Get-FileHash -LiteralPath $ModelZip).Hash -ne '961D5FF98A17F4AA6DE69864D0AA71FA5BAC682301D2B5D17A3F24C5C99A46D4') {
    throw 'Unexpected voice model checksum'
}
$license = Join-Path $cache 'Apache-2.0.txt'
if (!(Test-Path -LiteralPath $license)) {
    Invoke-WebRequest -Uri 'https://www.apache.org/licenses/LICENSE-2.0.txt' -OutFile $license
}
$bin = Join-Path $Destination 'app'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
Publish-AnyaHost $project $bin
Publish-AnyaHost $cli $bin
Expand-Archive -LiteralPath $ModelZip -DestinationPath $bin
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSES') -Destination $Destination -Recurse
Copy-Item -LiteralPath $license -Destination (Join-Path $Destination 'LICENSES')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\STUDIO.md') -Destination (Join-Path $Destination 'README.txt')
foreach ($launch in @{'Desktop'='anya-assistant-desktop.exe'; 'Console'='anya-assistant.exe --studio'}.GetEnumerator()) {
    $cmd = @('@echo off','cd /d "%~dp0app"',$launch.Value,'if errorlevel 1 pause')
    Set-Content -Path (Join-Path $Destination ($launch.Key + '.cmd')) -Value $cmd -Encoding Ascii
}
Write-Output $Destination
