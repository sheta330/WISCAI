# WISC Mind - Quick Test Script
$ErrorActionPreference = 'Stop'

Write-Host "============================================"
Write-Host "     WISC Mind - Quick Tests"
Write-Host "============================================"

# 1. Test PostgreSQL Connection
Write-Host "`n1. Testing PostgreSQL Connection..."
$env:PGPASSWORD = '+-9517538624*aA@'
$pgPath = "C:\Program Files\PostgreSQL\18\bin"

try {
    $result = & "$pgPath\psql.exe" -h localhost -p 1999 -U postgres -d postgres -c "SELECT version();" -t -A 2>&1
    if ($LASTEXITCODE -eq 0) {
        Write-Host "   [OK] PostgreSQL Connected: $result"
    } else {
        Write-Host "   [FAIL] $result"
        exit 1
    }
} catch {
    Write-Host "   [FAIL] $_"
    exit 1
}

# 2. Test Database List
Write-Host "`n2. Listing Databases..."
$dbs = & "$pgPath\psql.exe" -h localhost -p 1999 -U postgres -d postgres -c "\l" -t 2>&1 | Select-Object -First 10
$dbs | ForEach-Object { Write-Host "   $_" }

# 3. Check if wiscmind database exists
Write-Host "`n3. Checking for wiscmind database..."
$dbExists = & "$pgPath\psql.exe" -h localhost -p 1999 -U postgres -d postgres -c "SELECT 1 FROM pg_database WHERE datname='wiscmind';" -t -A 2>&1
if ($dbExists -match "1") {
    Write-Host "   [OK] wiscmind database exists"
} else {
    Write-Host "   [WARN] wiscmind not found - using postgres database"
}

# 4. Test Tables
Write-Host "`n4. Tables in database:"
$tables = & "$pgPath\psql.exe" -h localhost -p 1999 -U postgres -d postgres -c "SELECT table_name FROM information_schema.tables WHERE table_schema='public' ORDER BY table_name;" -t 2>&1
if ($tables) {
    $tables | ForEach-Object { Write-Host "   - $_" }
} else {
    Write-Host "   (No tables found)"
}

Write-Host "`n============================================"
Write-Host "     Database Tests Complete [OK]"
Write-Host "============================================"
