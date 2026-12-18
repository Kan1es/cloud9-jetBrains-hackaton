[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $GridPath,

    [Parameter(Mandatory)]
    [ValidatePattern('\A[0-9]+\z')]
    [string] $SeriesId,

    [ValidateRange(1, 25)]
    [int] $Samples = 3,

    [string] $Dotnet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$project = Join-Path (Split-Path $PSScriptRoot) 'src/Cloud9'
$assembly = Join-Path $project 'bin/Release/net10.0/Cloud9.dll'
$sdk = (Get-Command $Dotnet -CommandType Application).Source
$dataset = (Resolve-Path -LiteralPath $GridPath).Path
if (-not (Test-Path -LiteralPath $assembly -PathType Leaf)) {
    throw 'Build Cloud9 in Release before running this check.'
}

$previousDataPath = $env:Grid__DataPath
$previousDatabasePath = $env:Grid__DatabasePath
$previousEnvironment = $env:ASPNETCORE_ENVIRONMENT
$scratch = [IO.Directory]::CreateTempSubdirectory('cloud9-grid-check-')
$env:Grid__DataPath = $dataset
$env:Grid__DatabasePath = Join-Path $scratch.FullName 'analytics.duckdb'
$env:ASPNETCORE_ENVIRONMENT = 'Development'

function Invoke-VerifiedImport {
    $start = [Diagnostics.Stopwatch]::StartNew()
    $result = & $sdk $assembly import-grid-utility $SeriesId 2>&1
    if ($LASTEXITCODE -ne 0) { throw "GRID import failed: $result" }
    return [math]::Round($start.Elapsed.TotalMilliseconds)
}

function Measure-AnalyticsSnapshot {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $listener.Stop()
    $base = "http://127.0.0.1:$port"
    $stdout = Join-Path $scratch.FullName 'server.log'
    $stderr = Join-Path $scratch.FullName 'server-error.log'
    $launch = @{
        FilePath = $sdk
        ArgumentList = @(('"{0}"' -f $assembly), '--urls', $base)
        WorkingDirectory = $project
        RedirectStandardOutput = $stdout
        RedirectStandardError = $stderr
        PassThru = $true
    }
    if ($IsWindows) { $launch.WindowStyle = 'Hidden' }
    $server = Start-Process @launch
    try {
        $query = "?seriesId=$SeriesId"
        $usage = $null
        for ($attempt = 0; $attempt -lt 40 -and -not $usage; $attempt++) {
            if ($server.HasExited) { throw 'Analytics server exited during startup.' }
            try { $usage = Invoke-RestMethod "$base/api/utility/usage$query" -TimeoutSec 2 }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (-not $usage -or $usage.eligibleRounds -lt 1 -or $usage.castCount -lt 1) {
            throw 'The API did not return a populated Utility summary.'
        }
        $casts = Invoke-RestMethod "$base/api/utility/casts$query&limit=100" -TimeoutSec 30
        $team = $casts.items | Where-Object teamId | Select-Object -First 1 -ExpandProperty teamId
        if (-not $team) { throw 'The sample casts do not identify a team.' }
        $teamQuery = "$query&teamId=$([Uri]::EscapeDataString($team))"
        $routes = [ordered]@{
            Utility = "/api/utility/usage$query"
            Clusters = "/api/utility/clusters$query"
            Players = "/api/players$query"
            TradeClutch = "/api/players/trade-clutch$query"
            Report = "/api/reports/scouting$teamQuery"
        }
        $timings = foreach ($route in $routes.GetEnumerator()) {
            $response = Invoke-RestMethod "$base$($route.Value)" -TimeoutSec 30
            if ($route.Key -eq 'Players' -and @($response).Count -lt 1) { throw 'Player analytics returned no players.' }
            if ($route.Key -eq 'Report' -and @($response.insights).Count -lt 1) { throw 'The scouting report returned no insights.' }
            $elapsed = for ($sample = 0; $sample -lt $Samples; $sample++) {
                (Measure-Command { $null = Invoke-RestMethod "$base$($route.Value)" -TimeoutSec 30 }).TotalMilliseconds
            }
            [pscustomobject]@{
                Route = $route.Key
                MeanMs = [math]::Round(($elapsed | Measure-Object -Average).Average, 1)
            }
        }
        return [pscustomobject]@{ Usage = $usage; Timings = $timings }
    }
    finally {
        if (-not $server.HasExited) { Stop-Process -InputObject $server }
        $null = $server.WaitForExit(5000)
        $server.Dispose()
    }
}

try {
    $importMs = Invoke-VerifiedImport
    $first = Measure-AnalyticsSnapshot
    $reimportMs = Invoke-VerifiedImport
    $second = Measure-AnalyticsSnapshot
    foreach ($field in 'eligibleRounds', 'roundsWithCasts', 'castCount') {
        if ($first.Usage.$field -ne $second.Usage.$field) { throw "Reimport changed $field." }
    }
    [pscustomobject]@{
        Series = $SeriesId
        Rounds = $second.Usage.eligibleRounds
        Casts = $second.Usage.castCount
        ImportMs = $importMs
        ReimportMs = $reimportMs
        SamplesPerRoute = $Samples
        AfterReimport = $second.Timings
    }
}
finally {
    $env:Grid__DataPath = $previousDataPath
    $env:Grid__DatabasePath = $previousDatabasePath
    $env:ASPNETCORE_ENVIRONMENT = $previousEnvironment
    foreach ($file in 'analytics.duckdb', 'analytics.duckdb.wal', 'server.log', 'server-error.log') {
        $path = Join-Path $scratch.FullName $file
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    [IO.Directory]::Delete($scratch.FullName)
}
