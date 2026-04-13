#requires -Version 5.1
<#
.SYNOPSIS
    تشغيل جميع اختبارات WISC Mind
.DESCRIPTION
    يشغل اختبارات قاعدة البيانات والـ Backend معاً
.EXAMPLE
    .\Run-AllTests.ps1
    .\Run-AllTests.ps1 -Quick
#>

param(
    [switch]$Quick,
    [switch]$IncludeIntegration
)

$Green = "Green"
$Red = "Red"
$Yellow = "Yellow"
$Cyan = "Cyan"

Write-Host "╔════════════════════════════════════════════════════════════╗" -ForegroundColor $Cyan
Write-Host "║            WISC Mind - Complete Test Suite                 ║" -ForegroundColor $Cyan
Write-Host "╚════════════════════════════════════════════════════════════╝" -ForegroundColor $Cyan
Write-Host ""

$startTime = Get-Date
$errors = 0

# 1. استعادة الحزم
Write-Host "📦 استعادة حزم NuGet..." -ForegroundColor $Yellow
Push-Location "$PSScriptRoot"
dotnet restore 2>&1 | Out-Null
Pop-Location
Write-Host "   ✅ تم" -ForegroundColor $Green

# 2. اختبار قاعدة البيانات
Write-Host ""
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor $Cyan
Write-Host "🗄️  اختبار قاعدة البيانات" -ForegroundColor $Cyan
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor $Cyan

& "$PSScriptRoot\Test-Database.ps1" -TestAll:$IncludeIntegration
if ($LASTEXITCODE -ne 0) { $errors++ }

# 3. اختبار Backend
Write-Host ""
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor $Cyan
Write-Host "🌐 اختبار Backend API" -ForegroundColor $Cyan
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor $Cyan

& "$PSScriptRoot\Test-Backend.ps1" -TestAll:$IncludeIntegration
if ($LASTEXITCODE -ne 0) { $errors++ }

# 4. اختبارات الوحدة (Unit Tests)
Write-Host ""
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor $Cyan
Write-Host "🧪 اختبارات الوحدة (Unit Tests)" -ForegroundColor $Cyan
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor $Cyan

Push-Location "$PSScriptRoot"
$testOutput = dotnet test --verbosity normal 2>&1
$testExitCode = $LASTEXITCODE
Pop-Location

# عرض النتائج
$testOutput | ForEach-Object {
    if ($_ -match "✓|Passed|PASSED") { 
        Write-Host $_ -ForegroundColor $Green 
    }
    elseif ($_ -match "✗|Failed|FAILED|Error") { 
        Write-Host $_ -ForegroundColor $Red 
    }
    elseif ($_ -match "Skipped|WARN") { 
        Write-Host $_ -ForegroundColor $Yellow 
    }
    elseif ($_ -match "Total|Summary|Tests") { 
        Write-Host $_ -ForegroundColor $Cyan 
    }
    else { 
        Write-Host $_ 
    }
}

if ($testExitCode -eq 0) {
    Write-Host "   ✅ جميع Unit Tests ناجحة" -ForegroundColor $Green
} else {
    Write-Host "   ❌ بعض Unit Tests فشلت" -ForegroundColor $Red
    $errors++
}

# 5. التقرير النهائي
$endTime = Get-Date
$duration = $endTime - $startTime

Write-Host ""
Write-Host "╔════════════════════════════════════════════════════════════╗" -ForegroundColor $Cyan
Write-Host "║                    Test Summary                            ║" -ForegroundColor $Cyan
Write-Host "╚════════════════════════════════════════════════════════════╝" -ForegroundColor $Cyan

if ($errors -eq 0) {
    Write-Host "   ✅ جميع الاختبارات ناجحة!" -ForegroundColor $Green
} else {
    Write-Host "   ❌ $errors مجموعة اختبارات فشلت" -ForegroundColor $Red
}

Write-Host "   ⏱️ المدة: $($duration.ToString('mm\:ss'))" -ForegroundColor $Cyan
Write-Host ""

exit $errors
