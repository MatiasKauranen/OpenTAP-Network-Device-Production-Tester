param([switch]$InstallLocalSdk)
. "$PSScriptRoot/Environment.ps1"
Push-Location $repoRoot
try {
    $requiredSdk = (Get-Content global.json -Raw | ConvertFrom-Json).sdk.version
    if ($InstallLocalSdk) {
        New-Item -ItemType Directory -Force .tools | Out-Null
        Invoke-WebRequest -UseBasicParsing 'https://dot.net/v1/dotnet-install.ps1' -OutFile .tools/dotnet-install.ps1
        & ./.tools/dotnet-install.ps1 -Version $requiredSdk -InstallDir "$repoRoot/.tools/dotnet" -NoPath
        . "$PSScriptRoot/Environment.ps1"
    }
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0 -or $sdk -ne $requiredSdk) {
        throw "Install .NET SDK $requiredSdk or run ./scripts/Setup.ps1 -InstallLocalSdk."
    }
    & dotnet restore ProductionTester.sln --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Dependency restore failed.' }
}
finally { Pop-Location }
