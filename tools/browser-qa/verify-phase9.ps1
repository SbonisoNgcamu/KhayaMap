param()
$ErrorActionPreference = 'Stop'
$workspacePath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$artifactPath = Join-Path $workspacePath 'artifacts/phase-9'
$tag = [Guid]::NewGuid().ToString('N')
$databaseName = "KhayaMap_Test_Admin_$tag"
$mediaRoot = Join-Path $artifactPath "test-media-$tag"
$servers = @()
$databaseAttempted = $false
$environmentNames = @('ASPNETCORE_ENVIRONMENT','ConnectionStrings__KhayaMap','KhayaMapApi__BaseUrl','AccountApi__BaseUrl','PublicImages__RootPath','KHAYAMAP_QA_URL','KHAYAMAP_QA_API_URL','KHAYAMAP_QA_DATABASE')
$savedEnvironment = @{}
foreach ($name in $environmentNames) { $savedEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
New-Item -ItemType Directory -Path $mediaRoot -Force | Out-Null
try {
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ConnectionStrings__KhayaMap = "Server=lpc:.\SQLEXPRESS;Database=$databaseName;Integrated Security=true;Encrypt=false;TrustServerCertificate=false;Connect Timeout=5"
    $env:KhayaMapApi__BaseUrl = 'https://localhost:5881/'
    $env:AccountApi__BaseUrl = 'https://localhost:5881/'
    $env:PublicImages__RootPath = $mediaRoot
    $env:KHAYAMAP_QA_URL = 'https://localhost:5872'
    $env:KHAYAMAP_QA_API_URL = 'https://localhost:5881'
    $env:KHAYAMAP_QA_DATABASE = $databaseName
    $databaseAttempted = $true
    Push-Location $workspacePath
    try {
        & dotnet run --project KhayaMap.Api --no-build --launch-profile https -- --initialize-database *> (Join-Path $artifactPath 'initialize.log')
        if ($LASTEXITCODE -ne 0) { throw 'Landlord test database initialization failed; inspect artifacts/phase-9/initialize.log.' }
    } finally { Pop-Location }
    foreach ($server in @(@{Project='KhayaMap.Api';Port=5881}, @{Project='Accomodations';Port=5872})) {
        $directory = Join-Path $workspacePath $server.Project
        $executable = Join-Path $directory "bin/Debug/net8.0/$($server.Project).exe"
        $servers += Start-Process -FilePath $executable -WorkingDirectory $directory -ArgumentList @('--urls',"https://localhost:$($server.Port)",'--HttpsPort',"$($server.Port)") -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $artifactPath "$($server.Project).log") -RedirectStandardError (Join-Path $artifactPath "$($server.Project)-error.log")
    }
    foreach ($uri in @('https://localhost:5881/api/v1/health/ready','https://localhost:5872/Account/Login')) {
        $ready = $false
        for ($attempt = 0; $attempt -lt 30; $attempt++) {
            foreach ($server in $servers) { if ($server.HasExited) { throw 'A landlord verification server exited; inspect its logs.' } }
            try { $null = Invoke-WebRequest $uri -UseBasicParsing -TimeoutSec 2; $ready = $true; break } catch { Start-Sleep -Milliseconds 500 }
        }
        if (-not $ready) { throw "HTTPS landlord server did not become ready: $uri" }
    }
    & node (Join-Path $PSScriptRoot 'verify-admin.mjs')
    if ($LASTEXITCODE -ne 0) { throw 'Landlord browser checks failed.' }
} finally {
    foreach ($server in $servers) {
        if (-not $server.HasExited) { Stop-Process -Id $server.Id -ErrorAction SilentlyContinue; $server.WaitForExit(5000) | Out-Null }
    }
    if ($databaseAttempted -and $databaseName -match '^KhayaMap_Test_Admin_[a-f0-9]{32}$') {
        & sqlcmd -S 'lpc:.\SQLEXPRESS' -E -b -l 5 -d master -Q "IF DB_ID(N'$databaseName') IS NOT NULL BEGIN ALTER DATABASE [$databaseName] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$databaseName]; END;"
        if ($LASTEXITCODE -ne 0) { Write-Warning "Temporary administrator database cleanup failed: $databaseName" }
    }
    # Resolve and constrain the exact generated media directory before recursive cleanup.
    $resolvedMedia = [IO.Path]::GetFullPath($mediaRoot)
    $expectedParent = [IO.Path]::GetFullPath($artifactPath).TrimEnd('\') + '\'
    if ($resolvedMedia.StartsWith($expectedParent, [StringComparison]::OrdinalIgnoreCase) -and [IO.Path]::GetFileName($resolvedMedia) -match '^test-media-[a-f0-9]{32}$' -and (Test-Path -LiteralPath $resolvedMedia)) {
        Remove-Item -LiteralPath $resolvedMedia -Recurse -Force
    }
    foreach ($name in $environmentNames) { [Environment]::SetEnvironmentVariable($name, $savedEnvironment[$name], 'Process') }
}
