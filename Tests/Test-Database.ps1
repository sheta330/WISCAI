#requires -Version 5.1
# WISC Mind - Database Tests

param(
    [string]$ConnectionString = $null,
    [switch]$TestAll
)

$Green = "Green"
$Red = "Red"
$Yellow = "Yellow"
$Cyan = "Cyan"

Write-Host "============================================" -ForegroundColor $Cyan
Write-Host "     WISC Mind - Database Tests" -ForegroundColor $Cyan
Write-Host "============================================" -ForegroundColor $Cyan
Write-Host ""

# 1. Check PostgreSQL
Write-Host "1. Checking PostgreSQL..." -ForegroundColor $Yellow

$pgPath = "C:\Program Files\PostgreSQL\18\bin"
if (Test-Path $pgPath) {
    Write-Host "   [OK] PostgreSQL 18 found" -ForegroundColor $Green
    $env:Path = "$pgPath;$env:Path"
} else {
    Write-Host "   [FAIL] PostgreSQL 18 not found at $pgPath" -ForegroundColor $Red
    exit 1
}

# 2. Check commands
$psql = Get-Command psql -ErrorAction SilentlyContinue
$pgIsReady = Get-Command pg_isready -ErrorAction SilentlyContinue

if ($psql -and $pgIsReady) {
    Write-Host "   [OK] Commands available (psql, pg_isready)" -ForegroundColor $Green
} else {
    Write-Host "   [FAIL] Commands not available - add PostgreSQL to PATH" -ForegroundColor $Red
    exit 1
}

# 3. Test connection
Write-Host ""
Write-Host "2. Testing PostgreSQL connection..." -ForegroundColor $Yellow

if (-not $ConnectionString) {
    # محاولة قراءة من appsettings
    $devSettings = Get-Content "$PSScriptRoot\..\appsettings.Development.json" -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json
    if ($devSettings.ConnectionStrings.WiscMindDatabase) {
        $ConnectionString = $devSettings.ConnectionStrings.WiscMindDatabase
        Write-Host "   [INFO] Using Connection String from appsettings.Development.json" -ForegroundColor $Cyan
    } else {
        $ConnectionString = "Host=localhost;Port=1999;Database=postgres;Username=postgres;Password=+-9517538624*aA@"
        Write-Host "   [INFO] Using default Connection String" -ForegroundColor $Cyan
    }
}

# Extract data from Connection String
if ($ConnectionString -match "Host=(\w+)") { $host = $Matches[1] } else { $host = "localhost" }
if ($ConnectionString -match "Port=(\d+)") { $port = $Matches[1] } else { $port = "5432" }
if ($ConnectionString -match "Username=(\w+)") { $user = $Matches[1] } else { $user = "postgres" }

# Test pg_isready
$readyOutput = & pg_isready -h $host -p $port -U $user 2>&1
$readyExitCode = $LASTEXITCODE

if ($readyExitCode -eq 0) {
    Write-Host "   [OK] PostgreSQL running on $host`:$port" -ForegroundColor $Green
} else {
    Write-Host "   [FAIL] PostgreSQL not available: $readyOutput" -ForegroundColor $Red
    Write-Host ""
    Write-Host "   [TIP] Make sure:" -ForegroundColor $Yellow
    Write-Host "      - PostgreSQL service is running: pg_ctl start" -ForegroundColor $Yellow
    Write-Host "      - Connection String is correct" -ForegroundColor $Yellow
    exit 1
}

# 4. Test actual connection
Write-Host ""
Write-Host "3. Testing actual connection..." -ForegroundColor $Yellow

$testQuery = "SELECT version();"
try {
    $result = & psql "$ConnectionString" -c "$testQuery" -t -A 2>&1
    if ($LASTEXITCODE -eq 0) {
        Write-Host "   [OK] Connection successful!" -ForegroundColor $Green
        Write-Host "   [INFO] PostgreSQL: $result" -ForegroundColor $Cyan
    } else {
        Write-Host "   [FAIL] Connection failed: $result" -ForegroundColor $Red
        exit 1
    }
} catch {
    Write-Host "   [ERROR] $_" -ForegroundColor $Red
    exit 1
}

# 5. Check wiscmind database
Write-Host ""
Write-Host "4. Checking wiscmind database..." -ForegroundColor $Yellow

$dbCheck = & psql "$ConnectionString" -c "SELECT 1 FROM pg_database WHERE datname='wiscmind';" -t -A 2>&1
if ($dbCheck -match "1") {
    Write-Host "   [OK] Database wiscmind exists" -ForegroundColor $Green
} else {
    Write-Host "   [WARN] Database wiscmind not found" -ForegroundColor $Yellow
    Write-Host "      [TIP] Create it: CREATE DATABASE wiscmind;" -ForegroundColor $Cyan
}

# 6. Run .NET tests
Write-Host ""
Write-Host "5. Running database tests..." -ForegroundColor $Yellow

$testProject = "$PSScriptRoot\WiscMind.API.Tests.csproj"
if (Test-Path $testProject) {
    dotnet test $testProject --filter "FullyQualifiedName~Database" --no-restore -v n 2>&1 | ForEach-Object {
        if ($_ -match "Passed|passed") { Write-Host $_ -ForegroundColor $Green }
        elseif ($_ -match "Failed|failed") { Write-Host $_ -ForegroundColor $Red }
        else { Write-Host $_ }
    }
    
    if ($LASTEXITCODE -eq 0) {
        Write-Host "   [OK] All database tests passed" -ForegroundColor $Green
    } else {
        Write-Host "   [FAIL] Some tests failed" -ForegroundColor $Red
    }
} else {
    Write-Host "   [WARN] Test project not found" -ForegroundColor $Yellow
}

# 7. Additional tests
if ($TestAll) {
    Write-Host ""
    Write-Host "6. Additional tests..." -ForegroundColor $Yellow
    
    # List tables
    Write-Host "   [INFO] Tables in database:" -ForegroundColor $Cyan
    $tables = & psql "$ConnectionString" -c "SELECT table_name FROM information_schema.tables WHERE table_schema='public' ORDER BY table_name;" -t 2>&1
    $tables | ForEach-Object { Write-Host "      - $_" -ForegroundColor $Cyan }
}

Write-Host ""
Write-Host "============================================" -ForegroundColor $Cyan
Write-Host "     Database Test Complete [OK]" -ForegroundColor $Green
Write-Host "============================================" -ForegroundColor $Cyan
