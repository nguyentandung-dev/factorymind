$ErrorActionPreference = 'Stop'
$minimum = @{
    'FactoryMind.UnitTests' = 20
    'FactoryMind.IntegrationTests' = 69
    'FactoryMind.ArchitectureTests' = 7
}
$results = Join-Path ([IO.Path]::GetTempPath()) ("factorymind-" + [guid]::NewGuid())
# TRX can include exception messages and captured output. Print only aggregate counts.
try {
    dotnet test FactoryMind.sln --configuration Release --no-build --logger trx --results-directory $results *> $null
    $exitCode = $LASTEXITCODE
    if (!(Test-Path -LiteralPath $results)) { throw 'Test runner produced no results.' }

    $counts = @{}
    foreach ($file in Get-ChildItem -LiteralPath $results -Filter '*.trx') {
        [xml]$report = Get-Content -LiteralPath $file.FullName -Raw
        foreach ($result in $report.TestRun.Results.UnitTestResult) {
            if ($result.outcome -ne 'Passed') { throw 'A test failed or was skipped. Run dotnet test locally for details.' }
        }
        $summary = $report.TestRun.ResultSummary.Counters
        if (!$summary.total -or $summary.total -ne $summary.passed) { throw 'Incomplete test results.' }
        $assembly = [IO.Path]::GetFileNameWithoutExtension(@($report.TestRun.TestDefinitions.UnitTest)[0].storage)
        $counts[$assembly] = [int]$summary.passed
    }
    if ($exitCode -ne 0) { throw "dotnet test failed with exit code $exitCode." }
    foreach ($project in $minimum.Keys) {
        $passed = [int]$counts[$project]
        if ($passed -lt $minimum[$project]) { throw "Missing tests in $project ($passed passed)." }
        Write-Output "$project passed $passed tests."
    }
}
finally {
    if (Test-Path -LiteralPath $results) {
        Get-ChildItem -LiteralPath $results -Filter '*.trx' -File | Remove-Item
    }
}
