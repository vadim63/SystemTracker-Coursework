param(
    [string]$PgBin = "C:\Program Files\PostgreSQL\16\bin",
    [string]$Host_ = "localhost",
    [int]$Port = 5432,
    [string]$SuperUser = "postgres"
)
$ErrorActionPreference = "Stop"
& (Join-Path $PgBin "psql.exe") -X -h $Host_ -p $Port -U $SuperUser -d postgres -f (Join-Path $PSScriptRoot "install.sql")
if ($LASTEXITCODE -ne 0) { throw "Database installation failed." }
