<#
.SYNOPSIS
    Manual & Automated Endpoint Verification Script for Eleven Academy API.
.DESCRIPTION
    Runs HTTP requests against a local or remote Eleven Academy API instance,
    verifying both public endpoints and authenticated admin CRUD endpoints.
.PARAMETER BaseUrl
    Base URL of the running API instance. Default is http://localhost:5062.
.PARAMETER Email
    Admin email for login. Default is admin@example.com.
.PARAMETER Password
    Admin password for login. Default is Admin@123456!.
#>

param (
    [string]$BaseUrl = "http://localhost:5062",
    [string]$Email = "admin@example.com",
    [string]$Password = "Admin@123456!"
)

$ErrorActionPreference = "Continue"

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "  Eleven Academy API - Endpoints Verification Runner      " -ForegroundColor Cyan
Write-Host "  Target URL: $BaseUrl" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan

$results = [System.Collections.Generic.List[PSCustomObject]]::new()

function Test-Endpoint {
    param (
        [string]$Name,
        [string]$Method,
        [string]$Path,
        [hashtable]$Headers = @{},
        [object]$Body = $null,
        [int[]]$ExpectedStatusCodes = @(200, 201, 204)
    )

    $url = "$BaseUrl$Path"
    $status = 0
    $passed = $false
    $details = ""

    try {
        $params = @{
            Uri = $url
            Method = $Method
            Headers = $Headers
            TimeoutSec = 10
        }

        if ($Body -ne $null) {
            $params["Body"] = ($Body | ConvertTo-Json -Depth 10)
            $params["ContentType"] = "application/json; charset=utf-8"
        }

        $response = Invoke-RestMethod @params -ResponseHeadersVariable respHeaders -StatusCodeVariable statusCode
        $status = $statusCode

        if ($ExpectedStatusCodes -contains $status) {
            $passed = $true
            $details = "OK"
        } else {
            $details = "Unexpected status: $status"
        }
        return @{ Passed = $passed; Status = $status; Data = $response }
    }
    catch {
        if ($_.Exception.Response) {
            $status = [int]$_.Exception.Response.StatusCode
            if ($ExpectedStatusCodes -contains $status) {
                $passed = $true
                $details = "OK ($status)"
            } else {
                $details = "Failed with status: $status"
            }
        } else {
            $details = $_.Exception.Message
        }
        return @{ Passed = $passed; Status = $status; Data = $null }
    }
    finally {
        $color = if ($passed) { "Green" } else { "Red" }
        $mark = if ($passed) { "[PASS]" } else { "[FAIL]" }
        Write-Host ("{0,-7} {1,-6} {2,-45} Status: {3,-3} {4}" -f $mark, $Method, $Path, $status, $details) -ForegroundColor $color
        $results.Add([PSCustomObject]@{
            Name = $Name
            Method = $Method
            Path = $Path
            Status = $status
            Result = if ($passed) { "PASS" } else { "FAIL" }
        })
    }
}

# 1. Health & Status
Write-Host "`n--- 1. Health & Status ---" -ForegroundColor Yellow
Test-Endpoint -Name "Health Check" -Method "GET" -Path "/health" | Out-Null
Test-Endpoint -Name "API Status" -Method "GET" -Path "/api/v1/status" | Out-Null

# 2. Authentication
Write-Host "`n--- 2. Authentication ---" -ForegroundColor Yellow
$loginRes = Test-Endpoint -Name "Admin Login" -Method "POST" -Path "/api/v1/auth/login" `
    -Body @{ email = $Email; password = $Password } -ExpectedStatusCodes @(200)

$token = $null
if ($loginRes.Data -and $loginRes.Data.accessToken) {
    $token = $loginRes.Data.accessToken
    Write-Host ">> Successfully acquired JWT access token." -ForegroundColor Green
} else {
    Write-Host ">> WARNING: Could not authenticate. Admin endpoints will be skipped or return 401." -ForegroundColor DarkYellow
}

$authHeader = @{}
if ($token) {
    $authHeader = @{ "Authorization" = "Bearer $token" }
}

# 3. Public Endpoints
Write-Host "`n--- 3. Public Content (Anonymous) ---" -ForegroundColor Yellow
Test-Endpoint -Name "Public Site Settings (ar)" -Method "GET" -Path "/api/v1/site-settings?lang=ar" | Out-Null
Test-Endpoint -Name "Public Site Settings (en)" -Method "GET" -Path "/api/v1/site-settings?lang=en" | Out-Null
Test-Endpoint -Name "Public FAQ (ar)" -Method "GET" -Path "/api/v1/faq?lang=ar" | Out-Null
Test-Endpoint -Name "Public FAQ (en)" -Method "GET" -Path "/api/v1/faq?lang=en" | Out-Null
Test-Endpoint -Name "Public Gallery" -Method "GET" -Path "/api/v1/gallery" | Out-Null
Test-Endpoint -Name "Public Testimonials (ar)" -Method "GET" -Path "/api/v1/testimonials?lang=ar" | Out-Null
Test-Endpoint -Name "Public Testimonials (en)" -Method "GET" -Path "/api/v1/testimonials?lang=en" | Out-Null
Test-Endpoint -Name "Public Instructors" -Method "GET" -Path "/api/v1/instructors?page=1&pageSize=10&lang=ar" | Out-Null
Test-Endpoint -Name "Public Courses" -Method "GET" -Path "/api/v1/courses?page=1&pageSize=10&lang=ar" | Out-Null

# 4. Admin Endpoints (if authenticated)
if ($token) {
    Write-Host "`n--- 4. Admin Endpoints ---" -ForegroundColor Yellow

    # Admin Settings
    Test-Endpoint -Name "Admin: Get Site Settings" -Method "GET" -Path "/api/v1/admin/site-settings" -Headers $authHeader | Out-Null

    # Admin FAQ
    Test-Endpoint -Name "Admin: Get FAQ Items" -Method "GET" -Path "/api/v1/admin/faq" -Headers $authHeader | Out-Null

    # Admin Gallery
    Test-Endpoint -Name "Admin: Get Gallery" -Method "GET" -Path "/api/v1/admin/gallery" -Headers $authHeader | Out-Null

    # Admin Testimonials
    Test-Endpoint -Name "Admin: Get Testimonials" -Method "GET" -Path "/api/v1/admin/testimonials" -Headers $authHeader | Out-Null

    # Admin Instructors
    Test-Endpoint -Name "Admin: List Instructors" -Method "GET" -Path "/api/v1/admin/instructors?page=1&pageSize=10" -Headers $authHeader | Out-Null

    # Admin Courses
    Test-Endpoint -Name "Admin: List Courses" -Method "GET" -Path "/api/v1/admin/courses?page=1&pageSize=10" -Headers $authHeader | Out-Null

    # Admin Users
    Test-Endpoint -Name "Admin: List Users" -Method "GET" -Path "/api/v1/admin/users?page=1&pageSize=10" -Headers $authHeader | Out-Null

    # Admin Roles & Permissions
    Test-Endpoint -Name "Admin: List Roles" -Method "GET" -Path "/api/v1/admin/roles" -Headers $authHeader | Out-Null
    Test-Endpoint -Name "Admin: List Permissions" -Method "GET" -Path "/api/v1/admin/permissions" -Headers $authHeader | Out-Null

    # Course Creation CRUD Lifecycle
    Write-Host "`n--- 5. Admin Course Lifecycle (Create -> Read -> Update -> Delete) ---" -ForegroundColor Yellow
    $courseSlug = "test-course-" + [Guid]::NewGuid().ToString("N").Substring(0, 8)
    $createCoursePayload = @{
        slug = $courseSlug
        isPublished = $true
        displayOrder = 999
        translations = @(
            @{ languageCode = "ar"; title = "دورة تجريبية للاختبار"; description = "وصف اختباري"; summary = "موجز" },
            @{ languageCode = "en"; title = "Automated Test Course"; description = "Test description"; summary = "Summary" }
        )
    }

    $createdCourse = Test-Endpoint -Name "Admin: Create Course" -Method "POST" -Path "/api/v1/admin/courses" `
        -Headers $authHeader -Body $createCoursePayload -ExpectedStatusCodes @(201)

    if ($createdCourse.Data -and $createdCourse.Data.id) {
        $cId = $createdCourse.Data.id
        Test-Endpoint -Name "Admin: Get Course by ID" -Method "GET" -Path "/api/v1/admin/courses/$cId" -Headers $authHeader | Out-Null
        
        $updatePayload = @{
            slug = $courseSlug
            isPublished = $true
            displayOrder = 1000
            translations = @(
                @{ languageCode = "ar"; title = "دورة تجريبية (محدثة)"; description = "وصف محدث"; summary = "موجز" },
                @{ languageCode = "en"; title = "Automated Test Course (Updated)"; description = "Updated description"; summary = "Summary" }
            )
        }
        Test-Endpoint -Name "Admin: Update Course" -Method "PUT" -Path "/api/v1/admin/courses/$cId" -Headers $authHeader -Body $updatePayload | Out-Null
        
        Test-Endpoint -Name "Admin: Get Course Instructors" -Method "GET" -Path "/api/v1/admin/courses/$cId/instructors" -Headers $authHeader | Out-Null
        Test-Endpoint -Name "Admin: Delete Course" -Method "DELETE" -Path "/api/v1/admin/courses/$cId" -Headers $authHeader -ExpectedStatusCodes @(204) | Out-Null
    }
}

Write-Host "`n==========================================================" -ForegroundColor Cyan
$passedCount = ($results | Where-Object { $_.Result -eq "PASS" }).Count
$totalCount = $results.Count
Write-Host "Summary: $passedCount / $totalCount tests passed." -ForegroundColor (if ($passedCount -eq $totalCount) { "Green" } else { "Yellow" })
Write-Host "==========================================================" -ForegroundColor Cyan

