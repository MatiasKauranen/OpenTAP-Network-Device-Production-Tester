param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Release')
. "$PSScriptRoot/Environment.ps1"
$PSNativeCommandUseErrorActionPreference = $false
Push-Location $repoRoot
try {
    $tapDirectory = Join-Path $repoRoot "src/ProductionTester/bin/$Configuration/net9.0"
    $tap = Join-Path $tapDirectory 'tap.exe'
    if (!(Test-Path -LiteralPath $tap)) { throw "Build the $Configuration configuration first." }
    Copy-Item -LiteralPath "$repoRoot/Settings" -Destination $tapDirectory -Recurse -Force
    $invocation = Join-Path $repoRoot ("artifacts/demo-results/" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $invocation | Out-Null
    $cases = @(
        @{ Name = 'Healthy'; Verdict = 'Pass'; Exit = 0; Rows = 8 },
        @{ Name = 'VoltageFailure'; Verdict = 'Fail'; Exit = 30; Rows = 8 },
        @{ Name = 'CurrentFailureCritical'; Verdict = 'Fail'; Exit = 30; Rows = 4 },
        @{ Name = 'FirmwareFailure'; Verdict = 'Fail'; Exit = 30; Rows = 8 },
        @{ Name = 'TemperatureFailure'; Verdict = 'Fail'; Exit = 30; Rows = 8 },
        @{ Name = 'CommunicationFailure'; Verdict = 'Fail'; Exit = 30; Rows = 8 },
        @{ Name = 'MeasurementError'; Verdict = 'Error'; Exit = 50; Rows = 3 },
        @{ Name = 'ConnectionError'; Verdict = 'Error'; Exit = 50; Rows = 0 },
        @{ Name = 'MultipleDevices'; Verdict = 'Pass'; Exit = 0; Rows = 24 }
    )
    $summary = @()
    foreach ($case in $cases) {
        $existing = @(Get-ChildItem "$tapDirectory/Results" -Filter results.json -Recurse -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName)
        & $tap run "$repoRoot/TestPlans/$($case.Name).TapPlan" --settings $case.Name --non-interactive --quiet --log "$invocation/$($case.Name).log"
        $actualExit = $LASTEXITCODE
        if ($actualExit -ne $case.Exit) { throw "$($case.Name): expected exit $($case.Exit), received $actualExit." }
        $created = @(Get-ChildItem "$tapDirectory/Results" -Filter results.json -Recurse | Where-Object { $_.FullName -notin $existing })
        if ($created.Count -ne 1) { throw "$($case.Name): expected exactly one new JSON report." }
        $report = Get-Content -LiteralPath $created[0].FullName -Raw | ConvertFrom-Json
        if ($report.FinalVerdict -ne $case.Verdict -or $report.Results.Count -ne $case.Rows) {
            throw "$($case.Name): unexpected verdict or result count."
        }
        $csv = Join-Path $created[0].DirectoryName 'results.csv'
        if (!(Test-Path -LiteralPath $csv)) { throw "$($case.Name): missing CSV report." }
        $csvRows = @(Import-Csv -LiteralPath $csv)
        $csvSummary = @($csvRows | Where-Object RecordType -eq 'Summary')
        if ($csvSummary.Count -ne 1 -or $csvSummary[0].Verdict -ne $case.Verdict) { throw 'CSV summary mismatch.' }
        if ($case.Verdict -eq 'Error' -and [string]::IsNullOrWhiteSpace($report.ErrorDetails)) { throw 'Missing infrastructure error details.' }
        Copy-Item -LiteralPath $created[0].DirectoryName -Destination "$invocation/$($case.Name)-$($report.TestRunId)" -Recurse
        $summary += [pscustomobject]@{ Plan = $case.Name; Verdict = $report.FinalVerdict; Rows = $report.Results.Count; ExitCode = $actualExit }
    }
    $summary | ConvertTo-Json | Set-Content -LiteralPath "$invocation/summary.json" -Encoding UTF8
    $summary | Format-Table
    Write-Output "Verified demo reports: $invocation"
}
finally { Pop-Location }
