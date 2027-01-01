<#
.SYNOPSIS
Copies the pages in the folder Wiki to the wiki of this repository on GitHub.

.DESCRIPTION
GitHub only makes a wiki's own repository when its first page is saved. So do this once, in the browser: open the Wiki tab of the
repository, press "Create the first page", and then "Save page". What is in that page does not matter; it is replaced.
Pages on GitHub that are not in the folder Wiki stay as they are.

.EXAMPLE
.\publish-wiki.ps1
#>
param([string]$Address)
$ErrorActionPreference = 'Stop'

function Invoke-Git { & git @args; if ($LASTEXITCODE) { throw "git $($args[0]) failed" } }

if (-not $Address) { $Address = ((& git -C $PSScriptRoot remote get-url origin) -replace '\.git$') + '.wiki.git' }
$copy = Join-Path ([IO.Path]::GetTempPath()) "bolt-action-wiki-$PID"
try {
    & git clone --quiet $Address $copy
    if ($LASTEXITCODE) { throw 'The wiki was not found. Create its first page on GitHub: Wiki tab, "Create the first page", "Save page". Then run this again.' }
    Copy-Item (Join-Path $PSScriptRoot 'Wiki\*.md') $copy -Force
    Invoke-Git -C $copy add --all
    if (-not (& git -C $copy status --porcelain)) { Write-Host 'The wiki is up to date.'; return }
    Invoke-Git -C $copy commit --quiet -m 'Update the wiki'
    Invoke-Git -C $copy push --quiet
    Write-Host 'The wiki is published.'
}
finally { if (Test-Path $copy) { Remove-Item $copy -Recurse -Force } }
