param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$build = (Resolve-Path 'build').Path
$entries = Get-ChildItem $build -Recurse -File | ForEach-Object {
    $_.FullName.Substring($build.Length + 1).Replace('\', '/')
} | Sort-Object

if ($entries.Count -lt 22) { throw "Unexpectedly few payload files: $($entries.Count)" }
if ($entries -match 'QA|\.bak|Assembly-CSharp|UnityEngine|save0|autosave|BB\.exe|\.assets|hd-remaster/cache') {
    throw "Forbidden file in payload: $($entries -match 'QA|\.bak|Assembly-CSharp|UnityEngine|save0|autosave|BB\.exe|\.assets|hd-remaster/cache')"
}

if (Test-Path $Destination) { Remove-Item $Destination -Force }
$zip = [IO.Compression.ZipFile]::Open($Destination, 'Create')
try {
    foreach ($rel in $entries) {
        $full = Join-Path $build ($rel.Replace('/', '\'))
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $full, "BastardBonds-ModLoader/$rel")
    }
} finally { $zip.Dispose() }

$read = [IO.Compression.ZipFile]::OpenRead($Destination)
try {
    foreach ($rel in $entries) {
        $e = $read.GetEntry("BastardBonds-ModLoader/$rel")
        if (!$e -or !$e.Length) { throw "Missing or empty entry: $rel" }
        $s = $e.Open()
        try {
            $h1 = (Get-FileHash -InputStream $s).Hash
            $h2 = (Get-FileHash -LiteralPath (Join-Path $build ($rel.Replace('/', '\')))).Hash
            if ($h1 -ne $h2) { throw "Hash mismatch: $rel" }
        } finally { $s.Dispose() }
    }
    Write-Host "Verified $($read.Entries.Count) files in $Destination"
} finally { $read.Dispose() }
