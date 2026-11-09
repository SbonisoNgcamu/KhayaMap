param()
$ErrorActionPreference = 'Stop'
$workspacePath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$artifactPath = Join-Path $workspacePath 'artifacts/phase-4'
$tag = [Guid]::NewGuid().ToString('N')
$databaseName = "KhayaMap_Test_Browser_$tag"
$mediaRoot = Join-Path $artifactPath "test-media-$tag"
$imageKeys = @("$([Guid]::NewGuid().ToString('N')).png", "$([Guid]::NewGuid().ToString('N')).png")
$servers = @()
$databaseAttempted = $false
$environmentNames = @('ASPNETCORE_ENVIRONMENT','ConnectionStrings__KhayaMap','PublicImages__RootPath','KhayaMapApi__BaseUrl','KHAYAMAP_QA_URL','KHAYAMAP_QA_REQUIRE_GALLERY')
$savedEnvironment = @{}
foreach ($name in $environmentNames) { $savedEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
New-Item -ItemType Directory -Path $mediaRoot -Force | Out-Null
try {
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ConnectionStrings__KhayaMap = "Server=lpc:.\SQLEXPRESS;Database=$databaseName;Integrated Security=true;Encrypt=false;TrustServerCertificate=false;Connect Timeout=5"
    $env:PublicImages__RootPath = $mediaRoot
    $env:KhayaMapApi__BaseUrl = 'http://localhost:5381/'
    $env:KHAYAMAP_QA_URL = 'http://localhost:5372'
    $env:KHAYAMAP_QA_REQUIRE_GALLERY = 'true'
    $databaseAttempted = $true
    Push-Location $workspacePath
    try {
        & dotnet run --project KhayaMap.Api --no-build --launch-profile http -- --initialize-database --DevelopmentSeed:IncludeDemoListings=true *> (Join-Path $artifactPath 'initialize.log')
        if ($LASTEXITCODE -ne 0) { throw 'Browser test database initialization failed; inspect artifacts/phase-4/initialize.log.' }
    } finally { Pop-Location }

    # Tiny raster test fixtures only. These are not photographs and never enter KhayaMap.Development.
    $png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jY0kAAAAASUVORK5CYII=')
    foreach ($key in $imageKeys) { [IO.File]::WriteAllBytes((Join-Path $mediaRoot $key), $png) }
    $seedSql = "SET NOCOUNT ON; DECLARE @propertyId bigint=(SELECT Id FROM Properties WHERE Title=N'DEMO: Durban accommodation'); IF @propertyId IS NULL THROW 50000,'Missing demo fixture',1; INSERT INTO PropertyImages(PropertyId,StorageKey,AltText,IsCoverImage,DisplayOrder) VALUES(@propertyId,'$($imageKeys[0])',N'Browser test pixel A - not a property photograph',1,0),(@propertyId,'$($imageKeys[1])',N'Browser test pixel B - not a property photograph',0,1);"
    & sqlcmd -S 'lpc:.\SQLEXPRESS' -E -I -b -l 5 -d $databaseName -Q $seedSql
    if ($LASTEXITCODE -ne 0) { throw 'Browser image metadata fixture failed.' }
    foreach ($server in @(@{Project='KhayaMap.Api';Port=5381}, @{Project='Accomodations';Port=5372})) {
        $directory = Join-Path $workspacePath $server.Project
        $executable = Join-Path $directory "bin/Debug/net8.0/$($server.Project).exe"
        $servers += Start-Process -FilePath $executable -WorkingDirectory $directory -ArgumentList @('--urls',"http://localhost:$($server.Port)") -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $artifactPath "$($server.Project).log") -RedirectStandardError (Join-Path $artifactPath "$($server.Project)-error.log")
    }
    foreach ($uri in @('http://localhost:5381/api/v1/health/ready','http://localhost:5372/Diagnostics')) {
        $ready = $false
        for ($attempt = 0; $attempt -lt 30; $attempt++) {
            foreach ($server in $servers) { if ($server.HasExited) { throw 'A browser verification server exited; inspect its logs.' } }
            try { $null = Invoke-WebRequest $uri -UseBasicParsing -TimeoutSec 2; $ready = $true; break } catch { Start-Sleep -Milliseconds 500 }
        }
        if (-not $ready) { throw "Verification server did not become ready: $uri" }
    }
    & node (Join-Path $PSScriptRoot 'verify-details.mjs')
    if ($LASTEXITCODE -ne 0) { throw 'Property details browser checks failed.' }
} finally {
    foreach ($server in $servers) {
        if (-not $server.HasExited) { Stop-Process -Id $server.Id -ErrorAction SilentlyContinue; $server.WaitForExit(5000) | Out-Null }
    }
    if ($databaseAttempted -and $databaseName -match '^KhayaMap_Test_Browser_[a-f0-9]{32}$') {
        & sqlcmd -S 'lpc:.\SQLEXPRESS' -E -b -l 5 -d master -Q "IF DB_ID(N'$databaseName') IS NOT NULL BEGIN ALTER DATABASE [$databaseName] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$databaseName]; END;"
        if ($LASTEXITCODE -ne 0) { Write-Warning "Temporary browser database cleanup failed: $databaseName" }
    }
    foreach ($key in $imageKeys) { $path = Join-Path $mediaRoot $key; if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path } }
    if (Test-Path -LiteralPath $mediaRoot) { Remove-Item -LiteralPath $mediaRoot }
    foreach ($name in $environmentNames) { [Environment]::SetEnvironmentVariable($name, $savedEnvironment[$name], 'Process') }
}
