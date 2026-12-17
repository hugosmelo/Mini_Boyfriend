$ErrorActionPreference = 'Stop'

$minimumRelease = 533320 # .NET Framework 4.8.1
$releaseKeyPath = 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full'
$installerUrl = 'https://go.microsoft.com/fwlink/?linkid=2203305'

function Get-NetFrameworkRelease {
    if (-not (Test-Path -LiteralPath $releaseKeyPath)) {
        return 0
    }

    $release = (Get-ItemProperty -LiteralPath $releaseKeyPath -Name Release -ErrorAction SilentlyContinue).Release
    if ($null -eq $release) {
        return 0
    }

    return [int]$release
}

function Test-NetFramework481 {
    return (Get-NetFrameworkRelease) -ge $minimumRelease
}

try {
    if (Test-NetFramework481) {
        Write-Host '.NET Framework 4.8.1 is already installed. Friend Avatar is ready.' -ForegroundColor Green
        exit 0
    }

    Write-Host 'Downloading the official .NET Framework 4.8.1 installer from Microsoft...'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

    $installerPath = Join-Path $env:TEMP 'FriendAvatar-NetFramework-4.8.1-Offline.exe'
    Invoke-WebRequest -Uri $installerUrl -OutFile $installerPath -UseBasicParsing

    $signature = Get-AuthenticodeSignature -FilePath $installerPath
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation') {
        throw 'The downloaded installer did not have a valid Microsoft digital signature.'
    }

    Write-Host 'Windows may ask for permission to install the runtime.'
    $process = Start-Process -FilePath $installerPath -ArgumentList '/q /norestart' -Verb RunAs -Wait -PassThru
    if ($process.ExitCode -notin @(0, 3010, 1641)) {
        throw "The Microsoft installer returned error code $($process.ExitCode)."
    }

    if (-not (Test-NetFramework481)) {
        throw 'The installer finished, but .NET Framework 4.8.1 was not detected. Restart Windows and run this installer again.'
    }

    if ($process.ExitCode -in @(3010, 1641)) {
        Write-Host '.NET Framework 4.8.1 was installed. Restart Windows when convenient, then start Friend Avatar.' -ForegroundColor Green
    }
    else {
        Write-Host '.NET Framework 4.8.1 was installed. Friend Avatar is ready.' -ForegroundColor Green
    }

    exit 0
}
catch {
    Write-Host ''
    Write-Host 'Dependency setup could not finish.' -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    Write-Host 'If needed, download the official .NET Framework 4.8.1 Runtime from:'
    Write-Host 'https://dotnet.microsoft.com/download/dotnet-framework/net481'
    exit 1
}
