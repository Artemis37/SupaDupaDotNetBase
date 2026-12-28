<#
.SYNOPSIS
  Turns the changes you made by hand in your dev databases into Liquibase changesets (YAML), for every database.

.DESCRIPTION
  For each database in $Databases:
    1. Checks the dev database has no pending changesets (run `update` first if it has).
    2. Drops and recreates a throwaway "shadow" database and runs `update` on it, so it matches the changelog in git.
    3. Runs `diff-changelog` with your dev database as the reference, writing <folder>/changes/NNN-<Name>.yaml.
    4. Adds the new file to the end of <folder>/changelog.yaml.

  Then review the generated files (renames show up as drop + add, data changes aren't captured, there are no
  rollbacks). When they look right, run again with -Sync so your dev databases record them as applied.

.EXAMPLE
  .\generate-changes.ps1 -Name add-testcol

.EXAMPLE
  .\generate-changes.ps1 -Sync
#>
param(
    # Used in the generated file names: changes/003-<Name>.yaml
    [string] $Name = 'dev-changes',
    # After reviewing: mark the new changesets as applied on your dev databases.
    [switch] $Sync
)

# ============================== Settings: edit these ==============================

$Author = 'supadupa'

# Your dev SQL Servers (the databases you changed by hand). Each entry in $Databases has the port of its instance.
$DevServer   = 'localhost'
$DevUser     = 'sa'
$DevPassword = 'Password@1'

# Where the shadow databases go. They are DROPPED and recreated on every run, so use a dev server only.
# Each shadow database is created on the same instance as its dev database.
$ShadowServer   = $DevServer
$ShadowUser     = $DevUser
$ShadowPassword = $DevPassword
$ShadowSuffix   = '_LiquibaseShadow'   # shadow name = <first dev database><suffix>

# Object types to compare. 'data' is left out on purpose.
$DiffTypes = 'tables,columns,indexes,foreignkeys,primarykeys,uniqueconstraints,views'

# One entry per changelog. Folder holds changelog.yaml and changes/. Dev lists the dev databases using it:
# the first one is diffed (the one you changed by hand); with -Sync the others get the new changesets via `update`.
$Databases = @(
    @{ Folder = 'identity';     Port = 1434; Dev = @('SupaDupaIdentity') }
    @{ Folder = 'manufacturer'; Port = 1434; Dev = @('SupaDupaManufacturer') }
    @{ Folder = 'agency';       Port = 1435; Dev = @('SupaDupaAgencyShard1', 'SupaDupaAgencyShard2') }
    @{ Folder = 'sync';         Port = 1435; Dev = @('SupaDupaSync') }
    @{ Folder = 'sales';        Port = 1435; Dev = @('SupaDupaSales') }
    @{ Folder = 'payment';      Port = 1435; Dev = @('SupaDupaPayment') }
)

# $true if you made the same hand changes on every Agency shard: -Sync then marks them applied on all shards
# instead of running them on the others.
$AllShardsChangedByHand = $false

# ==================================================================================

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot   # Liquibase records changelog paths relative to this folder

if (-not $ShadowSuffix) { throw 'ShadowSuffix must not be empty: shadow databases are dropped on every run.' }

function Get-JdbcUrl([string] $Server, [int] $Port, [string] $Database) {
    "jdbc:sqlserver://${Server}:$Port;databaseName=$Database;encrypt=true;trustServerCertificate=true"
}

# Runs liquibase with connection settings passed as environment variables (keeps passwords off the command line).
function Invoke-Liquibase([string] $Database, [string[]] $Arguments, [hashtable] $ExtraEnv = @{}, [switch] $Capture) {
    $vars = @{
        LIQUIBASE_COMMAND_URL      = Get-JdbcUrl $DevServer $DevPort $Database
        LIQUIBASE_COMMAND_USERNAME = $DevUser
        LIQUIBASE_COMMAND_PASSWORD = $DevPassword
        LIQUIBASE_SHOW_BANNER      = 'false'
    }
    foreach ($k in $ExtraEnv.Keys) { $vars[$k] = $ExtraEnv[$k] }

    $saved = @{}
    foreach ($k in $vars.Keys) {
        $saved[$k] = [Environment]::GetEnvironmentVariable($k)
        [Environment]::SetEnvironmentVariable($k, $vars[$k])
    }
    try {
        # Liquibase writes progress to stderr; don't let PowerShell treat that as a failure. The exit code decides.
        $ErrorActionPreference = 'Continue'
        if ($Capture) { $output = & liquibase @Arguments | Out-String } else { & liquibase @Arguments | Out-Host }
        $code = $LASTEXITCODE
    }
    finally {
        foreach ($k in $saved.Keys) { [Environment]::SetEnvironmentVariable($k, $saved[$k]) }
    }
    if ($code -ne 0) {
        if ($Capture) { Write-Host $output }
        throw "liquibase $($Arguments -join ' ') failed on $Database (exit code $code)."
    }
    if ($Capture) { $output }
}

function Get-PendingCount([string] $Database, [string] $Changelog) {
    $out = Invoke-Liquibase $Database @("--changelog-file=$Changelog", 'status') -Capture
    if ($out -match '(\d+) changesets? ha(ve|s) not been applied') { return [int]$Matches[1] }
    if ($out -match 'is up to date') { return 0 }
    throw "Couldn't read 'liquibase status' output for ${Database}:`n$out"
}

function Invoke-ShadowServerSql([string] $Sql) {
    $cs = "Server=$ShadowServer,$ShadowPort;Database=master;User ID=$ShadowUser;Password=$ShadowPassword;Encrypt=True;TrustServerCertificate=True"
    $conn = New-Object System.Data.SqlClient.SqlConnection $cs
    $conn.Open()
    try {
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = $Sql
        [void]$cmd.ExecuteNonQuery()
    }
    finally { $conn.Dispose() }
}

function Remove-ShadowDatabase([string] $Database) {
    Invoke-ShadowServerSql @"
IF DB_ID(N'$Database') IS NOT NULL
BEGIN
    ALTER DATABASE [$Database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [$Database];
END;
"@
}

function New-ShadowDatabase([string] $Database) {
    Remove-ShadowDatabase $Database   # leftover from an interrupted run
    Invoke-ShadowServerSql "CREATE DATABASE [$Database];"
}

function Add-Include([string] $Changelog, [string] $RelativeFile) {
    $text = [IO.File]::ReadAllText((Resolve-Path $Changelog))
    $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $entry = "  - include:$nl      file: $RelativeFile$nl      relativeToChangelogFile: true$nl"
    if (-not $text.EndsWith("`n")) { $entry = $nl + $entry }
    [IO.File]::AppendAllText((Resolve-Path $Changelog), $entry, (New-Object System.Text.UTF8Encoding $false))
}

# ---------------------------------- -Sync ----------------------------------
if ($Sync) {
    foreach ($db in $Databases) {
        $DevPort   = $ShadowPort = $db.Port
        $changelog = "$($db.Folder)/changelog.yaml"
        for ($i = 0; $i -lt $db.Dev.Count; $i++) {
            $dev = $db.Dev[$i]
            if ($i -eq 0 -or $AllShardsChangedByHand) {
                Write-Host "`n== $dev : marking pending changesets as applied (changelog-sync)" -ForegroundColor Cyan
                Invoke-Liquibase $dev @("--changelog-file=$changelog", 'changelog-sync')
            }
            else {
                Write-Host "`n== $dev : applying pending changesets (update)" -ForegroundColor Cyan
                Invoke-Liquibase $dev @("--changelog-file=$changelog", 'update')
            }
        }
    }
    Write-Host "`nDone. Dev databases are in sync with the changelogs." -ForegroundColor Green
    return
}

# -------------------------------- Generate ---------------------------------
$generated = @()
foreach ($db in $Databases) {
    $DevPort   = $ShadowPort = $db.Port
    $folder    = $db.Folder
    $changelog = "$folder/changelog.yaml"
    $dev       = $db.Dev[0]
    $shadow    = "$dev$ShadowSuffix"
    if ($db.Dev -contains $shadow) { throw "Shadow database name '$shadow' is also a dev database." }

    Write-Host "`n== $folder ($dev)" -ForegroundColor Cyan

    $pending = Get-PendingCount $dev $changelog
    if ($pending -gt 0) {
        throw "$dev has $pending pending changeset(s). Run 'liquibase --changelog-file=$changelog update' on it first (or -Sync if you already generated them), then run this again."
    }

    $last = Get-ChildItem "$folder/changes" -File |
        Where-Object { $_.Name -match '^(\d+)-' } |
        ForEach-Object { [int]$Matches[1] } |
        Measure-Object -Maximum
    $next = [int]$last.Maximum + 1
    $fileName = '{0:D3}-{1}.yaml' -f $next, $Name
    $file = "$folder/changes/$fileName"

    Write-Host "Creating shadow database $shadow and applying $changelog"
    New-ShadowDatabase $shadow
    try {
        Invoke-Liquibase $shadow @("--changelog-file=$changelog", 'update') -ExtraEnv @{
            LIQUIBASE_COMMAND_URL      = Get-JdbcUrl $ShadowServer $ShadowPort $shadow
            LIQUIBASE_COMMAND_USERNAME = $ShadowUser
            LIQUIBASE_COMMAND_PASSWORD = $ShadowPassword
        }

        Write-Host "Comparing $dev with the changelog -> $file"
        # The shadow (changelog state) is the target; your dev database is the reference to copy changes from.
        Invoke-Liquibase $shadow @("--changelog-file=$file", 'diff-changelog') -ExtraEnv @{
            LIQUIBASE_COMMAND_URL                = Get-JdbcUrl $ShadowServer $ShadowPort $shadow
            LIQUIBASE_COMMAND_USERNAME           = $ShadowUser
            LIQUIBASE_COMMAND_PASSWORD           = $ShadowPassword
            LIQUIBASE_COMMAND_REFERENCE_URL      = Get-JdbcUrl $DevServer $DevPort $dev
            LIQUIBASE_COMMAND_REFERENCE_USERNAME = $DevUser
            LIQUIBASE_COMMAND_REFERENCE_PASSWORD = $DevPassword
            LIQUIBASE_COMMAND_DIFF_TYPES         = $DiffTypes
            LIQUIBASE_COMMAND_AUTHOR             = $Author
        }
    }
    finally {
        # Dropped even if update or diff-changelog failed (or you pressed Ctrl+C).
        try { Remove-ShadowDatabase $shadow; Write-Host "Dropped shadow database $shadow" }
        catch { Write-Warning "Couldn't drop shadow database ${shadow}: $($_.Exception.Message)" }
    }

    if ((Test-Path $file) -and (Select-String -Path $file -Pattern 'changeSet:' -Quiet)) {
        Add-Include $changelog "changes/$fileName"
        $generated += $file
        Write-Host "Created $file and added it to $changelog" -ForegroundColor Green
    }
    else {
        if (Test-Path $file) { Remove-Item $file }
        Write-Host 'No changes.' -ForegroundColor DarkGray
    }
}

Write-Host ''
if ($generated.Count -eq 0) {
    Write-Host 'Nothing changed: every dev database matches its changelog.' -ForegroundColor Green
}
else {
    Write-Host 'Generated:' -ForegroundColor Green
    $generated | ForEach-Object { Write-Host "  $_" }
    Write-Host @"

Next:
  1. Review them: renames show up as drop + add, data changes aren't captured, and there are no rollbacks.
  2. Run  .\generate-changes.ps1 -Sync  so your dev databases record them as applied.
  3. Commit. QA and production get them through 'liquibase update'.
"@
}
