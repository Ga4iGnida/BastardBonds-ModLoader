param([string]$UnityRefDir = '')
$ErrorActionPreference = 'Stop'

$root = (Get-Location).Path
$tempBase = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { Join-Path $root 'obj' }
$ref = Join-Path $tempBase 'BBRefs'
New-Item $ref -ItemType Directory -Force | Out-Null

$core = "$env:windir\Microsoft.NET\Framework\v2.0.50727\mscorlib.dll"
if ($UnityRefDir -and (Test-Path (Join-Path $UnityRefDir 'mscorlib.dll'))) {
    $core = Join-Path $UnityRefDir 'mscorlib.dll'
} elseif (!(Test-Path $core)) {
    nuget install Microsoft.NETFramework.ReferenceAssemblies.net35 -Version 1.0.3 -Source https://api.nuget.org/v3/index.json -OutputDirectory $ref -NonInteractive
    if ($LASTEXITCODE) { throw 'Cannot acquire .NET 3.5 reference assemblies' }
    $core = (Get-ChildItem $ref -Filter mscorlib.dll -Recurse | Select-Object -First 1).FullName
}

$csc = "$env:windir\Microsoft.NET\Framework\v4.0.30319\csc.exe"
$rtOpts = @('/nologo', '/codepage:65001', '/noconfig', '/nostdlib', '/target:library', "/r:$core")

if ($UnityRefDir -and (Test-Path (Join-Path $UnityRefDir 'UnityEngine.dll'))) {
    $unityDll = Join-Path $UnityRefDir 'UnityEngine.dll'
} else {
    $unityDll = Join-Path $ref 'UnityEngine.dll'
    & $csc @rtOpts "/out:$unityDll" ci\UnityApi.cs
    if ($LASTEXITCODE) { throw 'Cannot compile Unity API declarations' }
}

$out = Join-Path $root 'build'
New-Item -ItemType Directory -Force -Path @(
    $out,
    "$out\Mods\ru-localization\help",
    "$out\Mods\borderless",
    "$out\Mods\background",
    "$out\Mods\hd-remaster",
    "$out\tools",
    "$out\examples\HelloMod"
) | Out-Null

Write-Host 'Building BBModLoader.dll (CLR v2.0.50727)...'
& $csc @rtOpts "/r:$unityDll" "/out:$out\BBModLoader.dll" `
    src\Loader\MiniJson.cs src\Loader\ModManifest.cs src\Loader\ModApi.cs src\Loader\DisplayHost.cs src\Loader\ModLoader.cs
if ($LASTEXITCODE) { throw 'BBModLoader.dll build failed' }

Write-Host 'Building built-in mods...'
& $csc @rtOpts "/r:$unityDll" "/r:$out\BBModLoader.dll" "/out:$out\Mods\ru-localization\RuLocalization.dll" `
    mods\ru-localization\RuLocalization.cs mods\ru-localization\Russian.cs mods\ru-localization\Alphabet.cs
if ($LASTEXITCODE) { throw 'RuLocalization.dll build failed' }

& $csc @rtOpts "/r:$unityDll" "/r:$out\BBModLoader.dll" "/out:$out\Mods\borderless\BorderlessMod.dll" `
    mods\borderless\BorderlessMod.cs
if ($LASTEXITCODE) { throw 'BorderlessMod.dll build failed' }

& $csc @rtOpts "/r:$unityDll" "/r:$out\BBModLoader.dll" "/out:$out\Mods\background\BackgroundMod.dll" `
    mods\background\BackgroundMod.cs
if ($LASTEXITCODE) { throw 'BackgroundMod.dll build failed' }

& $csc @rtOpts "/r:$unityDll" "/r:$out\BBModLoader.dll" "/out:$out\Mods\hd-remaster\HDMod.dll" `
    mods\hd-remaster\HDMod.cs
if ($LASTEXITCODE) { throw 'HDMod.dll build failed' }

Write-Host 'Building HelloMod example...'
& $csc @rtOpts "/r:$unityDll" "/r:$out\BBModLoader.dll" "/out:$out\examples\HelloMod\HelloMod.dll" `
    examples\HelloMod\HelloMod.cs
if ($LASTEXITCODE) { throw 'HelloMod.dll build failed' }

# Verify CLR v2.0.50727 and strict minimal assembly references
Add-Type -Path "$root\Mono.Cecil.dll"
foreach ($dllInfo in @(
    @{ Path = "$out\BBModLoader.dll"; Expected = @('mscorlib', 'UnityEngine') },
    @{ Path = "$out\Mods\ru-localization\RuLocalization.dll"; Expected = @('BBModLoader', 'mscorlib', 'UnityEngine') },
    @{ Path = "$out\Mods\borderless\BorderlessMod.dll"; Expected = @('BBModLoader', 'mscorlib', 'UnityEngine') },
    @{ Path = "$out\Mods\background\BackgroundMod.dll"; Expected = @('BBModLoader', 'mscorlib', 'UnityEngine') },
    @{ Path = "$out\Mods\hd-remaster\HDMod.dll"; Expected = @('BBModLoader', 'mscorlib', 'UnityEngine') },
    @{ Path = "$out\examples\HelloMod\HelloMod.dll"; Expected = @('BBModLoader', 'mscorlib', 'UnityEngine') }
)) {
    $mod = [Mono.Cecil.ModuleDefinition]::ReadModule($dllInfo.Path)
    try {
        if ($mod.RuntimeVersion -ne 'v2.0.50727') {
            throw "$($dllInfo.Path): expected v2.0.50727, got $($mod.RuntimeVersion)"
        }
        $names = @($mod.AssemblyReferences | ForEach-Object { $_.Name } | Sort-Object)
        $exp = @($dllInfo.Expected | Sort-Object)
        if (($names -join ',') -ne ($exp -join ',')) {
            throw "$($dllInfo.Path): unexpected references [$($names -join ', ')] (expected [$($exp -join ', ')])"
        }
        Write-Host "  OK  $(Split-Path $dllInfo.Path -Leaf) ($($mod.RuntimeVersion), refs: $($names -join ', '))"
    } finally { $mod.Dispose() }
}

Write-Host 'Building BBSetup.exe and BBModManager.exe...'
& $csc /nologo /codepage:65001 /target:exe "/r:$root\Mono.Cecil.dll" "/out:$out\BBSetup.exe" `
    src\Loader\MiniJson.cs src\Loader\ModManifest.cs src\Setup\Patcher.cs src\Setup\Program.cs
if ($LASTEXITCODE) { throw 'BBSetup.exe build failed' }

& $csc /nologo /codepage:65001 /target:winexe "/r:$root\Mono.Cecil.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$out\BBModManager.exe" `
    src\Loader\MiniJson.cs src\Loader\ModManifest.cs src\Setup\Patcher.cs src\Manager\ModManager.cs
if ($LASTEXITCODE) { throw 'BBModManager.exe build failed' }

Copy-Item Mono.Cecil.dll, Cecil-LICENSE.txt, Install.cmd, Uninstall.cmd, BuildHD.cmd, README.md, MODDING.md $out -Force
Copy-Item tools\build_hd.py "$out\tools\build_hd.py" -Force
Copy-Item mods\ru-localization\mod.json, mods\ru-localization\ru.tsv "$out\Mods\ru-localization\" -Force
Copy-Item mods\ru-localization\help\*.png "$out\Mods\ru-localization\help\" -Force
Copy-Item mods\borderless\mod.json "$out\Mods\borderless\" -Force
Copy-Item mods\background\mod.json "$out\Mods\background\" -Force
Copy-Item mods\hd-remaster\mod.json "$out\Mods\hd-remaster\" -Force
Copy-Item examples\HelloMod\mod.json, examples\HelloMod\HelloMod.cs, examples\HelloMod\Build.cmd "$out\examples\HelloMod\" -Force
Write-Host 'Build complete!'
