# Dot-sourced by scripts\Build-Setup.ps1 and Build-AllSetup.ps1: the commits its installer is built from, which are the
# app's own and those of what the business's four apps share, and none of another app's.

# What every app is built from beside its own folder, from the repository's top.
$script:SharedPaths = @(':(top)Shared', ':(top)Directory.Build.props', ':(top)Directory.Packages.props', ':(top)global.json')

# How many commits changed the app in $Folder or what it shares: the last part of its version, which a change to Shared\ has
# to raise too, or Windows would keep the copy installed. --full-history counts merges as the count did before the apps were
# brought into one repository, so a version never drops below one already installed. Nothing when Git can't say.
function Get-CommitCount([string]$Folder) {
    $count = git -C $Folder rev-list --count --full-history HEAD -- . @script:SharedPaths
    if ($LASTEXITCODE -eq 0) { "$count".Trim() }
}

# The version the app's setup has at this commit: its window's ApplicationDisplayVersion (1.0) and its commits. Nothing when
# either can't be told.
function Get-AppVersion([string]$Folder) {
    $app = Split-Path -Leaf $Folder
    $project = Join-Path $Folder "src\$app.Maui\$app.Maui.csproj"
    $display = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.ApplicationDisplayVersion |
        Where-Object { $_ } | Select-Object -First 1
    $commits = Get-CommitCount $Folder
    if ($display -and $commits) { "$display.$commits" }
}

# Whether any of it has changes not committed, which the installer would carry under the last commit's version.
function Test-Uncommitted([string]$Folder) {
    [bool](git -C $Folder status --porcelain -- . @script:SharedPaths)
}
