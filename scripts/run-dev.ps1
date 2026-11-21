# Starts the TOVI API for local development with your LiveKit project.
# It asks for the three LiveKit values and keeps them only in this PowerShell session.
param(
    [string]$Database = "$PSScriptRoot\..\tovi-dev.db"
)

$hostUrl = Read-Host "LiveKit URL (for example wss://your-project.livekit.cloud)"
$key = Read-Host "LiveKit API key"
$secretSecure = Read-Host "LiveKit API secret" -AsSecureString
$secret = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secretSecure))

if ($hostUrl -notmatch '^wss?://' -or $hostUrl -match '(?i)your-|example|placeholder') {
    Write-Host "That URL is a placeholder. Copy the real one from the LiveKit Cloud project settings." -ForegroundColor Red
    exit 1
}

$env:Database__Provider = "Sqlite"
$env:ConnectionStrings__Tovi = "Data Source=$Database"
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_URLS = "http://127.0.0.1:5088"
$env:LiveKit__Host = $hostUrl
$env:LiveKit__ApiKey = $key
$env:LiveKit__ApiSecret = $secret

Set-Location "$PSScriptRoot\.."
dotnet run --project src/Tovi.Api --no-launch-profile
