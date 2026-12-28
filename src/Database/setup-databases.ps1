<#
.SYNOPSIS
  Creates the databases that don't exist yet and applies every Liquibase changelog. Safe to run again.

.DESCRIPTION
  Reads each *.properties file in this folder, waits for its SQL Server, creates the database if it is missing and
  runs `liquibase update`. It never drops or empties anything.

.EXAMPLE
  .\src\Database\setup-databases.ps1
  Both SQL Server instances (docker/manufacturer and docker/agency) must be running.

.EXAMPLE
  .\src\Database\setup-databases.ps1 -Stack agency
  Only the databases of docker/agency.
#>
param(
    [ValidateSet('all', 'manufacturer', 'agency')]
    [string] $Stack = 'all',
    [int] $WaitSeconds = 90
)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot   # Liquibase records changelog paths relative to this folder
try {
    $names = switch ($Stack) {
        'manufacturer' { 'identity.properties', 'manufacturer.properties' }
        'agency'       { 'agency-*.properties', 'sync.properties', 'sales.properties', 'payment.properties' }
        default        { '*.properties' }
    }
    foreach ($file in Get-ChildItem $names) {
        $settings = @{}
        foreach ($line in Get-Content $file) {
            if ($line -match '^([\w-]+):\s*(.+)$') { $settings[$Matches[1]] = $Matches[2].Trim() }
        }
        if ($settings['url'] -notmatch '//([^:;]+):(\d+);databaseName=(\w+)') { throw "Can't read the url in $($file.Name)." }
        $server, $port, $database = $Matches[1], $Matches[2], $Matches[3]

        Write-Host "`n== $database on ${server}:$port" -ForegroundColor Cyan
        $connection = New-Object System.Data.SqlClient.SqlConnection (
            "Server=$server,$port;Database=master;User ID=$($settings['username']);Password=$($settings['password']);" +
            'Encrypt=True;TrustServerCertificate=True;Connect Timeout=5')

        $deadline = (Get-Date).AddSeconds($WaitSeconds)
        while ($true) {
            try { $connection.Open(); break }
            catch {
                if ((Get-Date) -gt $deadline) { throw "Can't connect to ${server}:$port. $($_.Exception.Message)" }
                Start-Sleep -Seconds 2
            }
        }
        try {
            $command = $connection.CreateCommand()
            $command.CommandText = "IF DB_ID(N'$database') IS NULL CREATE DATABASE [$database];"
            [void]$command.ExecuteNonQuery()
        }
        finally { $connection.Dispose() }

        # Liquibase writes progress to stderr; the exit code decides.
        $ErrorActionPreference = 'Continue'
        & liquibase "--defaults-file=$($file.Name)" --show-banner=false update
        $code = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        if ($code -ne 0) { throw "liquibase update failed on $database (exit code $code)." }
    }
    Write-Host "`nAll databases are up to date." -ForegroundColor Green
}
finally { Pop-Location }
