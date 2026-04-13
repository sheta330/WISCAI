# PowerShell script to verify database tables using Npgsql directly
$connectionString = "Host=localhost;Port=1999;Database=WISC_Mined_FULL;Username=postgres;Password='+-9517538624*aA@'"

# Load Npgsql from NuGet cache or project
$npgsqlPath = Get-ChildItem -Path "$env:USERPROFILE\.nuget\packages\npgsql" -Recurse -Filter "Npgsql.dll" | Select-Object -First 1 -ExpandProperty FullName

if (-not $npgsqlPath) {
    # Try to find it in the project's build output
    $npgsqlPath = "d:\WISC\AI\bin\Debug\net8.0\Npgsql.dll"
}

if (Test-Path $npgsqlPath) {
    Add-Type -Path $npgsqlPath
} else {
    Write-Host "Npgsql.dll not found. Please install: Install-Package Npgsql"
    exit 1
}

try {
    $conn = [Npgsql.NpgsqlConnection]::new($connectionString)
    $conn.Open()
    
    # Check tables
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = @"
SELECT schemaname, tablename 
FROM pg_tables 
WHERE schemaname NOT IN ('pg_catalog', 'information_schema')
ORDER BY schemaname, tablename
"@
    
    $reader = $cmd.ExecuteReader()
    Write-Host "=== Tables in Database ===" -ForegroundColor Green
    while ($reader.Read()) {
        $schema = $reader["schemaname"]
        $table = $reader["tablename"]
        Write-Host "$schema.$table"
    }
    $reader.Close()
    
    # Check specifically for DatabasesRegistry
    $cmd2 = $conn.CreateCommand()
    $cmd2.CommandText = "SELECT COUNT(*) FROM \"DatabasesRegistry\""
    try {
        $count = $cmd2.ExecuteScalar()
        Write-Host "`n✅ DatabasesRegistry table exists and is accessible (Count: $count)" -ForegroundColor Green
    } catch {
        Write-Host "`n❌ Cannot access DatabasesRegistry: $($_.Exception.Message)" -ForegroundColor Red
        
        # Try with lowercase
        $cmd3 = $conn.CreateCommand()
        $cmd3.CommandText = "SELECT COUNT(*) FROM databasesregistry"
        try {
            $count = $cmd3.ExecuteScalar()
            Write-Host "✅ But 'databasesregistry' (lowercase) works!" -ForegroundColor Yellow
        } catch {
            Write-Host "❌ Lowercase version also fails" -ForegroundColor Red
        }
    }
    
    $conn.Close()
} catch {
    Write-Host "Connection failed: $($_.Exception.Message)" -ForegroundColor Red
}
