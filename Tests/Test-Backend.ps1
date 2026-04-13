#requires -Version 5.1
<#
.SYNOPSIS
    سكربت اختبار Backend API
.DESCRIPTION
    يختبر الـ API endpoints ويتحقق من صحة الاستجابات
.PARAMETER BaseUrl
    رابط الـ API الأساسي
.PARAMETER Wait
    الانتظار حتى يعمل الـ API (if not running)
.PARAMETER TestAll
    تشغيل جميع الاختبارات بما في ذلك اختبارات التكامل
.EXAMPLE
    .\Test-Backend.ps1
    .\Test-Backend.ps1 -BaseUrl "http://localhost:5000"
    .\Test-Backend.ps1 -Wait -TestAll
#>

param(
    [string]$BaseUrl = "http://localhost:5233",
    [switch]$Wait,
    [switch]$TestAll
)

# الألوان
$Green = "Green"
$Red = "Red"
$Yellow = "Yellow"
$Cyan = "Cyan"

Write-Host "============================================" -ForegroundColor $Cyan
Write-Host "     WISC Mind - Backend API Tests" -ForegroundColor $Cyan
Write-Host "============================================" -ForegroundColor $Cyan
Write-Host ""

# 1. التحقق من .NET SDK
Write-Host "1. التحقق من .NET SDK..." -ForegroundColor $Yellow
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Host "   ❌ .NET SDK غير مثبت" -ForegroundColor $Red
    exit 1
}

$version = dotnet --version
Write-Host "   ✅ .NET SDK: $version" -ForegroundColor $Green

# 2. بناء المشروع
Write-Host ""
Write-Host "2. بناء المشروع..." -ForegroundColor $Yellow

$apiProject = "$PSScriptRoot\..\WiscMind.API.csproj"
Push-Location "$PSScriptRoot\.."

try {
    $buildOutput = dotnet build $apiProject -c Release --nologo 2>&1
    if ($LASTEXITCODE -eq 0) {
        Write-Host "   ✅ تم بناء المشروع بنجاح" -ForegroundColor $Green
    } else {
        Write-Host "   ❌ فشل بناء المشروع:" -ForegroundColor $Red
        $buildOutput | Select-Object -Last 10 | ForEach-Object { Write-Host "      $_" -ForegroundColor $Red }
        exit 1
    }
} finally {
    Pop-Location
}

# 3. التحقق من الـ API
Write-Host ""
Write-Host "3. اختبار الاتصال بالـ API..." -ForegroundColor $Yellow

$healthEndpoint = "$BaseUrl/health"
$apiRunning = $false
$maxAttempts = if ($Wait) { 30 } else { 1 }
$attempt = 0

while ($attempt -lt $maxAttempts -and -not $apiRunning) {
    $attempt++
    try {
        $response = Invoke-RestMethod -Uri $healthEndpoint -Method GET -TimeoutSec 5 -ErrorAction Stop
        $apiRunning = $true
        Write-Host "   ✅ API يعمل على $BaseUrl" -ForegroundColor $Green
    } catch {
        if ($Wait) {
            Write-Host "   ⏳ محاولة $attempt... انتظر أو ابدأ الـ API" -ForegroundColor $Yellow
            Start-Sleep -Seconds 2
        } else {
            Write-Host "   ❌ API غير متاح على $BaseUrl" -ForegroundColor $Red
            Write-Host ""
            Write-Host "   💡 ابدأ الـ API:" -ForegroundColor $Cyan
            Write-Host "      cd $PSScriptRoot\.." -ForegroundColor $Cyan
            Write-Host "      dotnet run" -ForegroundColor $Cyan
            
            $startApi = Read-Host "`nهل تريد بدء الـ API تلقائياً؟ (Y/N)"
            if ($startApi -eq 'Y' -or $startApi -eq 'y') {
                Write-Host "`n   🚀 بدء الـ API..." -ForegroundColor $Cyan
                Start-Process powershell -ArgumentList "-Command cd '$PSScriptRoot\..'; dotnet run; Read-Host 'Press Enter'" -WindowStyle Normal
                Write-Host "   ⏳ انتظر 10 ثوانٍ..." -ForegroundColor $Yellow
                Start-Sleep -Seconds 10
                
                # إعادة المحاولة
                try {
                    $response = Invoke-RestMethod -Uri $healthEndpoint -Method GET -TimeoutSec 5 -ErrorAction Stop
                    $apiRunning = $true
                    Write-Host "   ✅ API يعمل الآن!" -ForegroundColor $Green
                } catch {
                    Write-Host "   ❌ لم يتمكن من الاتصال" -ForegroundColor $Red
                    exit 1
                }
            } else {
                exit 1
            }
        }
    }
}

if (-not $apiRunning) {
    Write-Host "   ❌ API غير متاح بعد الانتظار" -ForegroundColor $Red
    exit 1
}

# 4. اختبار Endpoints
Write-Host ""
Write-Host "4. اختبار API Endpoints..." -ForegroundColor $Yellow

$endpoints = @(
    @{ Name = "Health Check"; Url = "$BaseUrl/health"; Method = "GET" },
    @{ Name = "Swagger"; Url = "$BaseUrl/swagger"; Method = "GET" },
    @{ Name = "Swagger JSON"; Url = "$BaseUrl/swagger/v1/swagger.json"; Method = "GET" }
)

foreach ($endpoint in $endpoints) {
    try {
        $response = Invoke-RestMethod -Uri $endpoint.Url -Method $endpoint.Method -TimeoutSec 10 -ErrorAction Stop
        Write-Host "   ✅ $($endpoint.Name)" -ForegroundColor $Green
    } catch {
        Write-Host "   ❌ $($endpoint.Name): $($_.Exception.Message)" -ForegroundColor $Red
    }
}

# 5. اختبار SmartQuery Mock
Write-Host ""
Write-Host "5. اختبار SmartQuery (Mock)..." -ForegroundColor $Yellow

$mockBody = @{
    userRequest = "رصيد العميل أحمد"
} | ConvertTo-Json

try {
    $response = Invoke-RestMethod -Uri "$BaseUrl/api/smartquery/test-mock" `
        -Method POST `
        -ContentType "application/json" `
        -Body $mockBody `
        -TimeoutSec 30
    
    if ($response.success) {
        Write-Host "   ✅ SmartQuery Mock API ناجح" -ForegroundColor $Green
        Write-Host "      Session ID: $($response.sessionId)" -ForegroundColor $Cyan
        Write-Host "      Tables: $($response.databaseInfo.tableCount)" -ForegroundColor $Cyan
    } else {
        Write-Host "   ⚠️ SmartQuery رجع Success=false" -ForegroundColor $Yellow
    }
} catch {
    Write-Host "   ❌ SmartQuery فشل: $($_.Exception.Message)" -ForegroundColor $Red
}

# 6. اختبار Connection
Write-Host ""
Write-Host "6. اختبار Connection Endpoint..." -ForegroundColor $Yellow

$testConnectionBody = @{
    connectionString = "Server=invalid;Database=test;User Id=test;Password=test;"
    databaseType = "sqlserver"
} | ConvertTo-Json

try {
    $response = Invoke-RestMethod -Uri "$BaseUrl/api/smartquery/test-connection" `
        -Method POST `
        -ContentType "application/json" `
        -Body $testConnectionBody `
        -TimeoutSec 10
    
    if (-not $response.success) {
        Write-Host "   ✅ التحقق من الـ Connection String يعمل (رفض invalid)" -ForegroundColor $Green
    } else {
        Write-Host "   ⚠️ قبل Connection غير صالح" -ForegroundColor $Yellow
    }
} catch {
    Write-Host "   ✅ API يرجع خطأ للـ Connection غير الصالح" -ForegroundColor $Green
}

# 7. تشغيل اختبارات .NET
Write-Host ""
Write-Host "7. تشغيل اختبارات الـ Backend..." -ForegroundColor $Yellow

$testProject = "$PSScriptRoot\WiscMind.API.Tests.csproj"
if (Test-Path $testProject) {
    dotnet test $testProject --filter "FullyQualifiedName~API" --no-restore -v n 2>&1 | ForEach-Object {
        if ($_ -match "✓|Passed") { Write-Host $_ -ForegroundColor $Green }
        elseif ($_ -match "✗|Failed") { Write-Host $_ -ForegroundColor $Red }
        else { Write-Host $_ }
    }
    
    if ($LASTEXITCODE -eq 0) {
        Write-Host "   ✅ جميع اختبارات الـ Backend ناجحة" -ForegroundColor $Green
    } else {
        Write-Host "   ❌ بعض الاختبارات فشلت" -ForegroundColor $Red
    }
} else {
    Write-Host "   ⚠️ مشروع الاختبارات غير موجود" -ForegroundColor $Yellow
}

# 8. اختبارات الأداء
if ($TestAll) {
    Write-Host ""
    Write-Host "8. اختبارات الأداء..." -ForegroundColor $Yellow
    
    Write-Host "   ⏱️ اختبار زمن الاستجابة..." -ForegroundColor $Cyan
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    
    1..10 | ForEach-Object {
        $null = Invoke-RestMethod -Uri $healthEndpoint -Method GET -TimeoutSec 5
    }
    
    $stopwatch.Stop()
    $avgTime = [math]::Round($stopwatch.ElapsedMilliseconds / 10, 2)
    Write-Host "   ✅ متوسط زمن الاستجابة: $avgTime ms" -ForegroundColor $Green
}

Write-Host ""
Write-Host "============================================" -ForegroundColor $Cyan
Write-Host "     اكتمل اختبار Backend API ✅" -ForegroundColor $Green
Write-Host "============================================" -ForegroundColor $Cyan
