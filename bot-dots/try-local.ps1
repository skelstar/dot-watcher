# Tries a bot on your own machine, end to end: makes a test group that allows guests, starts the bot service, and sends it
# one bot that walks a short route into that group. Start the server first (start-local.ps1 in the repo root).
#
#   ./bot-dots/try-local.ps1                 # a 1.5 km route, 4 min/km, about 6 minutes in all
#   ./bot-dots/try-local.ps1 -Pace 200 -Meters 800
#
# Then join the printed code in the app, the simulator or the web client to see the bot on the map. Stop the service
# window to end it. Nothing here touches anything but your local server and database.
param(
    [int]$Port = 8080,
    [int]$Meters = 1500,
    [int]$Pace = 240,
    [double]$Lat = -41.2865,
    [double]$Lon = 174.7762
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$server = "http://localhost:$Port"
$service = 'http://localhost:5099'
$admin = @{ Authorization = 'Bearer dev-token' }

# Needs "Bots:ServiceSecret" on the server: appsettings.Development.json sets it to dev-bot-secret.
Invoke-RestMethod "$server/health" -ErrorAction SilentlyContinue | Out-Null

Write-Host 'Switching on guest join...'
Invoke-RestMethod -Method Put "$server/admin/features/guest-join" -Headers $admin -ContentType 'application/json' -Body '{"enabled":true}' | Out-Null

Write-Host 'Making a test group that allows guests...'
$name = "BOT$(Get-Random -Minimum 1000 -Maximum 9999)"
$organiser = Invoke-RestMethod -Method Post "$server/auth/register" -ContentType 'application/json' `
    -Body (@{ username = "bot-try-$name".ToLower(); password = 'correct-horse-password'; displayName = 'OR' } | ConvertTo-Json)
$group = Invoke-RestMethod -Method Post "$server/sessions" -ContentType 'application/json' `
    -Headers @{ Authorization = "Bearer $($organiser.accessToken)" } `
    -Body (@{ sessionName = $name; maxLengthHours = 12 } | ConvertTo-Json)
Invoke-RestMethod -Method Patch "$server/admin/groups/$($group.sessionId)" -Headers $admin -ContentType 'application/json' -Body '{"allowGuests":true}' | Out-Null

Write-Host 'Starting the bot service...'
$env:BotDots__ServerUrl = $server
$env:BotDots__ServiceSecret = 'dev-bot-secret'
$env:BotDots__ServiceToken = 'dev-service-token'
$env:ASPNETCORE_URLS = $service
Start-Process pwsh -ArgumentList '-NoExit', '-Command', "Set-Location '$root/bot-dots/BotDots.Service'; dotnet run" | Out-Null
for ($i = 0; $i -lt 60; $i++) {
    try { Invoke-RestMethod "$service/healthz" | Out-Null; break } catch { Start-Sleep -Seconds 2 }
}

# A straight route due north from the start point.
$points = 0..10 | ForEach-Object {
    $lat = $Lat + ($Meters * $_ / 10) / 111320.0
    "<trkpt lat=`"$lat`" lon=`"$Lon`"/>"
}
$gpx = "<gpx><trk><trkseg>$($points -join '')</trkseg></trk></gpx>"

Write-Host 'Sending the bot...'
$instruction = @{
    botId = "try-$name".ToLower(); type = 'route'; initials = 'BT'; joinCode = $group.inviteCode
    gpx = $gpx; paceSecPerKm = $Pace; endStillSeconds = 30
} | ConvertTo-Json
Invoke-RestMethod -Method Post "$service/bots" -Headers @{ Authorization = 'Bearer dev-service-token' } -ContentType 'application/json' -Body $instruction | Out-Null

Write-Host ''
Write-Host "Group code: $($group.inviteCode)  (group '$name')" -ForegroundColor Green
Write-Host "The bot starts at $Lat, $Lon and walks $Meters m north at $Pace s/km, then stands still for 30 s and stops."
Write-Host "Status: Invoke-RestMethod $service/bots -Headers @{ Authorization = 'Bearer dev-service-token' }"
