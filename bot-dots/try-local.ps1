# Tries a bot from your own machine. Two ways:
#
# 1. Against your local server (start-local.ps1 first). It makes a test group that allows guests, starts the bot
#    service, and sends it one bot:
#
#      ./bot-dots/try-local.ps1                      # a 1.5 km route, 4 min/km, about 6 minutes in all
#      ./bot-dots/try-local.ps1 -Pace 200 -Meters 800
#
# 2. Against another server, such as production. The bot service still runs here; it just posts there. You give it the
#    server's address, its Bots:ServiceSecret, and the invite code of an existing test group that allows guests (and
#    the server needs the guest-join switch on):
#
#      ./bot-dots/try-local.ps1 -ServerUrl https://dot-watcher-server.skelstar.io -Secret <secret> -JoinCode ABC123
#
# Then join the printed code in the app, the simulator or the web client to see the bot on the map. Close the service
# window to stop it; the server then deletes the bot about 15 minutes later. Against a real server this is a real group:
# use a test one.
param(
    [string]$ServerUrl = '',
    [string]$Secret = 'dev-bot-secret',
    [string]$JoinCode = '',
    [int]$Port = 8080,
    [int]$Meters = 1500,
    [int]$Pace = 240,
    [double]$Lat = -41.2865,
    [double]$Lon = 174.7762
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$remote = $ServerUrl -ne ''
$server = if ($remote) { $ServerUrl.TrimEnd('/') } else { "http://localhost:$Port" }
$service = 'http://localhost:5099'
$serviceToken = 'dev-service-token'

if ($remote) {
    if ($JoinCode -eq '') { throw 'With -ServerUrl, give -JoinCode: the invite code of a test group that allows guests.' }
    if ($Secret -eq 'dev-bot-secret') { throw 'With -ServerUrl, give -Secret: that server''s Bots:ServiceSecret.' }
    $code = $JoinCode
    $label = $JoinCode
    Write-Host "Using $server and the existing group $JoinCode."
} else {
    # Needs "Bots:ServiceSecret" on the local server: appsettings.Development.json sets it to dev-bot-secret.
    $admin = @{ Authorization = 'Bearer dev-token' }
    Write-Host 'Switching on guest join...'
    Invoke-RestMethod -Method Put "$server/admin/features/guest-join" -Headers $admin -ContentType 'application/json' -Body '{"enabled":true}' | Out-Null

    Write-Host 'Making a test group that allows guests...'
    $label = "BOT$(Get-Random -Minimum 1000 -Maximum 9999)"
    $organiser = Invoke-RestMethod -Method Post "$server/auth/register" -ContentType 'application/json' `
        -Body (@{ username = "bot-try-$label".ToLower(); password = 'correct-horse-password'; displayName = 'OR' } | ConvertTo-Json)
    $group = Invoke-RestMethod -Method Post "$server/sessions" -ContentType 'application/json' `
        -Headers @{ Authorization = "Bearer $($organiser.accessToken)" } `
        -Body (@{ sessionName = $label; maxLengthHours = 12 } | ConvertTo-Json)
    Invoke-RestMethod -Method Patch "$server/admin/groups/$($group.sessionId)" -Headers $admin -ContentType 'application/json' -Body '{"allowGuests":true}' | Out-Null
    $code = $group.inviteCode
}

Write-Host 'Starting the bot service...'
$env:BotDots__ServerUrl = $server
$env:BotDots__ServiceSecret = $Secret
$env:BotDots__ServiceToken = $serviceToken
$env:ASPNETCORE_URLS = $service
Start-Process pwsh -ArgumentList '-NoExit', '-Command', "Set-Location '$root/bot-dots/BotDots.Service'; dotnet run" | Out-Null
for ($i = 0; $i -lt 60; $i++) {
    try { Invoke-RestMethod "$service/healthz" | Out-Null; break } catch { Start-Sleep -Seconds 2 }
}

# A straight route due north from the start point.
$points = 0..10 | ForEach-Object {
    $pointLat = $Lat + ($Meters * $_ / 10) / 111320.0
    "<trkpt lat=`"$pointLat`" lon=`"$Lon`"/>"
}
$gpx = "<gpx><trk><trkseg>$($points -join '')</trkseg></trk></gpx>"

Write-Host 'Sending the bot...'
$instruction = @{
    botId = "try-$label-$(Get-Random -Minimum 100 -Maximum 999)".ToLower(); type = 'route'; initials = 'BT'; joinCode = $code
    gpx = $gpx; paceSecPerKm = $Pace; endStillSeconds = 30
} | ConvertTo-Json
Invoke-RestMethod -Method Post "$service/bots" -Headers @{ Authorization = "Bearer $serviceToken" } -ContentType 'application/json' -Body $instruction | Out-Null

Write-Host ''
Write-Host "Group code: $code" -ForegroundColor Green
Write-Host "The bot starts at $Lat, $Lon and walks $Meters m north at $Pace s/km, then stands still for 30 s and stops."
Write-Host "Status (a refused join shows as Failed, with the reason): Invoke-RestMethod $service/bots -Headers @{ Authorization = 'Bearer $serviceToken' }"
