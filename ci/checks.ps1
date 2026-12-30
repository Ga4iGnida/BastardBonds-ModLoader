$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
$build = Join-Path $root 'build'
$out = & "$build\BBSetup.exe" "$root" verify
if ($LASTEXITCODE -or $out -ne 'OK') { throw "BBSetup verify failed: $out" }

# Unit-test MiniJson and ModManifest.Sort using a tiny net40 harness in temp dir
$tempDir = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { Join-Path $root 'obj' }
New-Item $tempDir -ItemType Directory -Force | Out-Null
$testCs = Join-Path $tempDir 'LoaderTests.cs'
$testExe = Join-Path $tempDir 'LoaderTests.exe'
@'
using System;
using System.Collections.Generic;
using BBModAPI;

class LoaderTests {
    static void Assert(bool ok, string msg) { if (!ok) throw new Exception("ASSERT FAILED: " + msg); }
    static int Main() {
        var obj = MiniJson.ParseObject("{\n  \"id\": \"demo\",\n  \"name\": \"Demo \\\"Mod\\\"\",\n  \"version\": \"1.2.3\",\n  \"enabled\": true,\n  \"priority\": 5,\n  \"requires\": [\"ru-localization\"],\n  \"loadAfter\": [\"a\", \"b\"]\n}");
        Assert((string)obj["id"] == "demo", "id");
        Assert((string)obj["name"] == "Demo \"Mod\"", "escaped string");
        Assert((bool)obj["enabled"] == true, "bool");
        Assert((int)obj["priority"] == 5, "int");
        var req = (List<string>)obj["requires"];
        Assert(req.Count == 1 && req[0] == "ru-localization", "requires");

        // Sort honoring loadAfter and dropping missing required dep
        var a = new ModManifest { Id = "a", Entry = "a.dll", LoadAfter = new List<string> { "b" } };
        var b = new ModManifest { Id = "b", Entry = "b.dll" };
        var c = new ModManifest { Id = "c", Entry = "c.dll", Requires = new List<string> { "missing" } };
        List<string> errs;
        var sorted = ModManifest.Sort(new List<ModManifest> { a, b, c }, new List<string> { "a", "b", "c" }, out errs);
        Assert(sorted.Count == 2, "expected 2 sorted mods, got " + sorted.Count);
        Assert(sorted[0].Id == "b" && sorted[1].Id == "a", "expected [b,a]");
        Assert(errs.Count == 1, "expected 1 missing-dep warning");

        // Circular dependency fallback should not hang or drop mods
        var x = new ModManifest { Id = "x", Entry = "x.dll", LoadAfter = new List<string> { "y" } };
        var y = new ModManifest { Id = "y", Entry = "y.dll", LoadAfter = new List<string> { "x" } };
        var cyc = ModManifest.Sort(new List<ModManifest> { x, y }, null, out errs);
        Assert(cyc.Count == 2 && errs.Count == 1, "cycle fallback");

        // Validate real mod.json manifests in build/Mods/
        foreach (string id in new[] { "ru-localization", "borderless", "background", "hd-remaster" }) {
            var m = ModManifest.Load("build/Mods/" + id);
            Assert(m.Id == id && m.Entry.EndsWith(".dll"), "manifest " + id);
        }
        var hm = ModManifest.Load("build/examples/HelloMod");
        Assert(hm.Id == "hello-mod", "manifest hello-mod");

        Console.WriteLine("ALL LOADER TESTS PASSED");
        return 0;
    }
}
'@ | Set-Content $testCs -Encoding utf8

$csc = "$env:windir\Microsoft.NET\Framework\v4.0.30319\csc.exe"
& $csc /nologo /codepage:65001 /target:exe "/out:$testExe" `
    src\Loader\MiniJson.cs src\Loader\ModManifest.cs $testCs
if ($LASTEXITCODE) { throw 'Test compile failed' }
& $testExe
if ($LASTEXITCODE) { throw 'Loader unit tests failed' }

# Verify ru.tsv integrity
$lines = (Get-Content 'mods\ru-localization\ru.tsv' -Encoding UTF8).Count
if ($lines -lt 10000) { throw "ru.tsv too small: $lines lines" }
$pngs = @(Get-ChildItem 'mods\ru-localization\help' -Filter '*.png').Count
if ($pngs -ne 9) { throw "Expected 9 help/atlas PNGs, found $pngs" }
Write-Host "Verified ru.tsv ($lines rows) and $pngs PNG assets"
