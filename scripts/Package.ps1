param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Release')
. "$PSScriptRoot/Environment.ps1"
$PSNativeCommandUseErrorActionPreference = $false
Push-Location $repoRoot
try {
    $tapDirectory = Join-Path $repoRoot "src/ProductionTester/bin/$Configuration/net9.0"
    $tap = Join-Path $tapDirectory 'tap.exe'
    if (!(Test-Path -LiteralPath $tap)) { throw "Build the $Configuration configuration first." }
    New-Item -ItemType Directory -Force artifacts/packages | Out-Null
    Copy-Item -LiteralPath "$repoRoot/README.md" -Destination "$tapDirectory/README.md" -Force
    $package = Join-Path $repoRoot 'artifacts/packages/Production.Tester.1.0.0.TapPackage'
    # Stage sources and run packaging from the OpenTAP installation directory.
    [xml]$definition = Get-Content -LiteralPath "$repoRoot/package.xml" -Raw
    foreach ($file in $definition.Package.Files.File) {
        if ($file.Path -like '*.dll') { $file.SetAttribute('SourcePath', 'ProductionTester.dll') }
        else { $file.SetAttribute('SourcePath', 'README.md') }
    }
    $definitionPath = Join-Path $tapDirectory 'production-package.xml'
    $definition.Save($definitionPath)
    Push-Location $tapDirectory
    try {
        & $tap package create $definitionPath --out $package
        if ($LASTEXITCODE -ne 0) { throw 'TapPackage creation failed.' }
    }
    finally { Pop-Location }

    # Install into a fresh OpenTAP installation to catch dependency and discovery errors.
    $smoke = Join-Path $repoRoot ("artifacts/package-smoke/" + [guid]::NewGuid().ToString('N'))
    $runtime = Join-Path $env:NUGET_PACKAGES 'opentap/9.35.0/build/runtimes/win-x64'
    New-Item -ItemType Directory -Force $smoke | Out-Null
    Copy-Item -Path "$runtime/*" -Destination $smoke -Recurse
    & "$smoke/tap.exe" package install $package --target $smoke --non-interactive --no-cache --repository $smoke
    if ($LASTEXITCODE -ne 0) { throw 'TapPackage installation failed.' }
    Copy-Item -LiteralPath "$repoRoot/Settings" -Destination $smoke -Recurse
    & "$smoke/tap.exe" run "$repoRoot/TestPlans/Healthy.TapPlan" --settings Healthy --non-interactive --quiet
    if ($LASTEXITCODE -ne 0) { throw 'Installed plugin smoke test failed.' }
    $reports = @(Get-ChildItem "$smoke/Results" -Filter results.json -Recurse)
    if ($reports.Count -ne 1) { throw 'Installed plugin did not write a report.' }
    $report = Get-Content -LiteralPath $reports[0].FullName -Raw | ConvertFrom-Json
    if ($report.FinalVerdict -ne 'Pass' -or $report.Results.Count -ne 8) { throw 'Installed plugin report mismatch.' }
    Write-Output "Created and verified $package"
}
finally { Pop-Location }
