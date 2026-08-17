[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
Push-Location $repositoryRoot
try {
    $trackedFiles = @(git ls-files)
    if ($LASTEXITCODE -ne 0) {
        throw 'The current directory is not a Git repository.'
    }

    $forbiddenNames = @(
        '.env',
        'agent-settings.dat',
        'agent-reminders.dat',
        'agent-config.local.json'
    )
    $badNames = @($trackedFiles | Where-Object {
        $leaf = [IO.Path]::GetFileName($_)
        $forbiddenNames -contains $leaf -or $_ -match '(^|/)(secrets|assets/local|community-packs/local)/'
    })

    $secretPattern = 'sk-[A-Za-z0-9_-]{20,}|gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|AKIA[0-9A-Z]{16}'
    $secretFiles = @()
    if ($trackedFiles.Count -gt 0) {
        $secretFiles = @(git grep -I -l -E $secretPattern -- . 2>$null)
        if ($LASTEXITCODE -notin @(0, 1)) {
            throw 'The credential scan failed to run.'
        }
    }

    $badPng = New-Object System.Collections.Generic.List[string]
    foreach ($png in @($trackedFiles | Where-Object { $_ -match '\.png$' })) {
        if ($png -notmatch '^community-packs/([^/]+)/') {
            $badPng.Add($png)
            continue
        }
        $packId = $Matches[1]
        if ($packId -eq '_template' -or
            -not (Test-Path -LiteralPath (Join-Path $repositoryRoot "community-packs\$packId\manifest.json"))) {
            $badPng.Add($png)
        }
    }

    if ($badNames.Count -gt 0 -or $secretFiles.Count -gt 0 -or $badPng.Count -gt 0) {
        if ($badNames.Count -gt 0) {
            Write-Error ('Forbidden machine-local files: ' + ($badNames -join ', '))
        }
        if ($secretFiles.Count -gt 0) {
            Write-Error ('Potential credential files (values are not printed): ' + ($secretFiles -join ', '))
        }
        if ($badPng.Count -gt 0) {
            Write-Error ('PNG files must be under community-packs/<pack-id>/ with a manifest.json: ' + ($badPng -join ', '))
        }
        exit 1
    }

    Write-Host "Repository audit passed: $($trackedFiles.Count) tracked files, no local secrets or private PNG paths detected."
}
finally {
    Pop-Location
}

exit 0
