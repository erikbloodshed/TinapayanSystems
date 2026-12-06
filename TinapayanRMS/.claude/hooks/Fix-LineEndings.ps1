# A Claude Code PostToolUse hook (.claude/settings.json, after each Bash or PowerShell call):
# turns every CRLF or mixed text file in the working copy, tracked or untracked and not ignored,
# back to LF, as .gitattributes (eol=lf) has it. Python's text writes and dotnet ef write CRLF on Windows.
# It rewrites bytes, so a BOM and the encoding are kept; it drops a run of \r before \n (\r\r\n too).
# A tracked file whose content then matches the index is re-added, which stages nothing but clears
# the stale stat Git would otherwise show as modified. It tells Claude which files it fixed.
$ErrorActionPreference = 'Stop'

function ConvertTo-LfBytes([byte[]] $b) {
    $n = $b.Length
    $out = [IO.MemoryStream]::new($n)
    $start = 0
    while ($true) {
        $i = [Array]::IndexOf($b, [byte]13, $start)
        if ($i -lt 0) { break }
        $j = $i
        while ($j -lt $n -and $b[$j] -eq 13) { $j++ }
        if ($j -lt $n -and $b[$j] -eq 10) {
            $out.Write($b, $start, $i - $start)   # up to the \r run, which is dropped
        }
        else {
            $out.Write($b, $start, $j - $start)   # a lone \r is kept
        }
        $start = $j
    }
    $out.Write($b, $start, $n - $start)
    return , $out.ToArray()
}

try {
    $root = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { git rev-parse --show-toplevel }
    Set-Location $root
    $fixed = [Collections.Generic.List[string]]::new()
    $tracked = [Collections.Generic.List[string]]::new()
    git -c core.quotePath=false ls-files --eol --cached --others --exclude-standard | ForEach-Object {
        # i/ is empty for an untracked file. Git counts a file with \r not before \n as binary (w/-text),
        # \r\r\n (a CRLF text written through Python's text mode) included: such a file is fixed only when
        # it's untracked or committed as LF text, holds no NUL byte, and has a \r\r\n.
        if ($_ -notmatch '^i/(\S*)\s+w/(crlf|mixed|-text)\s.*\t(.+)$') { return }
        $index = $Matches[1]
        $kind = $Matches[2]
        $path = $Matches[3]
        $isTracked = [bool] $index
        if ($kind -eq '-text' -and $index -notin '', 'lf') { return }
        try {
            $b = [IO.File]::ReadAllBytes($path)
            if ($kind -eq '-text') {
                if ([Array]::IndexOf($b, [byte]0) -ge 0) { return }
                $k = [Array]::IndexOf($b, [byte]13)
                $hasDoubled = $false
                while ($k -ge 0 -and $k + 2 -lt $b.Length) {
                    if ($b[$k + 1] -eq 13 -and $b[$k + 2] -eq 10) { $hasDoubled = $true; break }
                    $k = [Array]::IndexOf($b, [byte]13, $k + 1)
                }
                if (-not $hasDoubled) { return }
            }
            [IO.File]::WriteAllBytes($path, (ConvertTo-LfBytes $b))
            $fixed.Add($path)
            if ($isTracked) { $tracked.Add($path) }
        }
        catch {
            # A locked file (a running build, an open app) is left for the next run.
        }
    }
    foreach ($path in $tracked) {
        $indexHash = (git ls-files -s -- $path) -split '\s+' | Select-Object -Index 1
        if ($indexHash -and $indexHash -eq (git hash-object -- $path)) { git add -- $path }
    }
    if ($fixed.Count -gt 0) {
        $shown = ($fixed | Select-Object -First 10) -join ', '
        if ($fixed.Count -gt 10) { $shown += ", and $($fixed.Count - 10) more" }
        @{ hookSpecificOutput = @{
                hookEventName     = 'PostToolUse'
                additionalContext = "Line-ending hook: turned $($fixed.Count) CRLF file(s) back to LF: $shown."
            } } | ConvertTo-Json -Compress -Depth 3
    }
}
catch {
    # Never fail the tool call over line endings.
}
exit 0
