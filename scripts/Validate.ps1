param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Release')
. "$PSScriptRoot/Environment.ps1"
Push-Location $repoRoot
try {
    & dotnet restore ProductionTester.sln --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Dependency restore failed.' }
    & dotnet build ProductionTester.sln --configuration $Configuration --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    $testResults = Join-Path $repoRoot ("artifacts/test-results/$Configuration/" + [guid]::NewGuid().ToString('N'))
    & dotnet test ProductionTester.sln --configuration $Configuration --no-build --no-restore --logger 'trx;LogFileName=production-tests.trx' --results-directory $testResults
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    & "$PSScriptRoot/Run-Demos.ps1" -Configuration $Configuration
    & "$PSScriptRoot/Package.ps1" -Configuration $Configuration
}
finally { Pop-Location }
