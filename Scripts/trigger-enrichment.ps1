# Manual Metadata Enrichment Script
# This script triggers AI-powered enrichment for your Oracle database

$DatabaseId = "cf23f39a-7913-43b6-b97f-0bd02bdfb092"
$ApiUrl = "http://localhost:8080"

Write-Host "🧠 Adaptive Metadata Enricher - Manual Trigger" -ForegroundColor Cyan
Write-Host "================================================" -ForegroundColor Cyan
Write-Host ""

# Step 1: Check API Health
Write-Host "Step 1: Checking API health..." -ForegroundColor Yellow
$health = Invoke-RestMethod -Uri "$ApiUrl/health" -Method GET -ErrorAction SilentlyContinue
if ($health.status -eq "Healthy") {
    Write-Host "✅ API is healthy" -ForegroundColor Green
} else {
    Write-Host "❌ API is not responding. Please start the API first." -ForegroundColor Red
    exit 1
}
Write-Host ""

# Step 2: Check current enrichment status
Write-Host "Step 2: Checking current enrichment status..." -ForegroundColor Yellow
try {
    $status = Invoke-RestMethod -Uri "$ApiUrl/api/metadataenrichment/status/$DatabaseId" -Method GET
    Write-Host "Database: $($status.databaseName)" -ForegroundColor Cyan
    Write-Host "Total Tables: $($status.summary.totalTables)" -ForegroundColor White
    Write-Host "Enriched Tables: $($status.summary.enrichedTables)" -ForegroundColor Green
    Write-Host "User Defined: $($status.summary.userDefinedTables)" -ForegroundColor Blue
    Write-Host "Empty Descriptions: $($status.summary.emptyDescriptions)" -ForegroundColor Red
    
    # Show tables with empty descriptions
    $emptyTables = $status.tables | Where-Object { [string]::IsNullOrEmpty($_.tableDescription) }
    if ($emptyTables) {
        Write-Host "`nTables needing enrichment:" -ForegroundColor Yellow
        $emptyTables | ForEach-Object { Write-Host "  - $($_.tableName)" -ForegroundColor Gray }
    }
} catch {
    Write-Host "❌ Failed to get status: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
Write-Host ""

# Step 3: Trigger enrichment
Write-Host "Step 3: Triggering enrichment..." -ForegroundColor Yellow
Write-Host "This will use AI (Groq API) to generate bilingual descriptions..." -ForegroundColor Gray
$confirmation = Read-Host "Are you sure you want to proceed? (yes/no)"
if ($confirmation -ne "yes") {
    Write-Host "Enrichment cancelled." -ForegroundColor Yellow
    exit 0
}

try {
    Write-Host "`n🚀 Starting enrichment (this may take a few minutes)..." -ForegroundColor Cyan
    $result = Invoke-RestMethod -Uri "$ApiUrl/api/metadataenrichment/enrich/$DatabaseId" -Method POST
    
    Write-Host "`n✅ Enrichment Completed!" -ForegroundColor Green
    Write-Host "Duration: $($result.duration)" -ForegroundColor White
    Write-Host "Tables Enriched: $($result.statistics.tablesEnriched)" -ForegroundColor Green
    Write-Host "Columns Enriched: $($result.statistics.columnsEnriched)" -ForegroundColor Green
    Write-Host "Tables Skipped: $($result.statistics.tablesSkipped)" -ForegroundColor Yellow
    
    if ($result.insights) {
        Write-Host "`nInsights:" -ForegroundColor Cyan
        $result.insights | ForEach-Object { Write-Host "  $_" -ForegroundColor Gray }
    }
    
} catch {
    Write-Host "❌ Enrichment failed: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

Write-Host "`n🎉 Done! You can now test fuzzy matching with the enriched descriptions." -ForegroundColor Green
