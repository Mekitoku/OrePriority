# Joins Script\Program.cs and the shared classes into Script\Script.cs for the programmable block.
$root = $PSScriptRoot
$utf8 = New-Object System.Text.UTF8Encoding($false)
$text = [IO.File]::ReadAllText("$root\Script\Program.cs", $utf8).TrimEnd() + "`n"
foreach ($name in 'RefineryControl', 'OreSorter', 'PrioritySettings') {
    $shared = [IO.File]::ReadAllText("$root\Shared\$name.cs", $utf8)
    $match = [regex]::Match($shared, '(?s)// <script>\r?\n(.*?)\r?\n    // </script>')
    if (-not $match.Success) { throw "Markers not found in $name.cs" }
    $text += "`n" + ($match.Groups[1].Value -replace '(?m)^    ', '') + "`n"
}
[IO.File]::WriteAllText("$root\Script\Script.cs", ($text -replace "`r`n", "`n"), $utf8)
