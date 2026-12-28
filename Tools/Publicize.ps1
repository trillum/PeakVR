# Makes Libs\Publicized: copies of PEAK's code with every member public, so the mod can use internals without reflection.
# They are only for compiling, and are never shipped or loaded by the game. Git leaves them out, so run this once after
# cloning. Tools\Update-Libs.ps1 runs it too.
#   powershell -ExecutionPolicy Bypass -File Tools\Publicize.ps1
$ErrorActionPreference = 'Stop'

$libs = Join-Path (Split-Path $PSScriptRoot -Parent) 'Libs'
$publicDir = Join-Path $libs 'Publicized'
New-Item -ItemType Directory -Force $publicDir | Out-Null
$stale = 'Assembly-CSharp', 'Zorro.Settings.Runtime', 'Zorro.UI.Runtime', 'Zorro.ControllerSupport' | Where-Object {
    $target = Join-Path $publicDir "$_.dll"
    -not (Test-Path $target) -or (Get-Item $target).LastWriteTimeUtc -ne (Get-Item (Join-Path $libs "$_.dll")).LastWriteTimeUtc
}
if (-not $stale) { Write-Host 'The publicized copies are current.'; return }

$cecil = Join-Path $libs 'Bepinex\Mono.Cecil.dll'
Add-Type -Path $cecil
Add-Type -ReferencedAssemblies $cecil -TypeDefinition @'
using System.Linq;
using Mono.Cecil;
public static class Publicizer {
    static void Open(TypeDefinition t) {
        if (t.IsNested) t.IsNestedPublic = true; else t.IsPublic = true;
        foreach (var m in t.Methods) m.IsPublic = true;
        // A field-like event and its backing field share a name; publishing both would make it ambiguous.
        foreach (var f in t.Fields) if (!t.Events.Any(e => e.Name == f.Name)) f.IsPublic = true;
        foreach (var n in t.NestedTypes) Open(n);
    }
    public static void Run(string source, string target, string searchDir) {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(searchDir);
        using (var a = AssemblyDefinition.ReadAssembly(source, new ReaderParameters { AssemblyResolver = resolver })) {
            foreach (var t in a.MainModule.Types) Open(t);
            a.Write(target);
        }
    }
}
'@
foreach ($name in $stale) {
    $source = Get-Item (Join-Path $libs "$name.dll")
    $target = Join-Path $publicDir "$name.dll"
    [Publicizer]::Run($source.FullName, $target, $libs)
    (Get-Item $target).LastWriteTimeUtc = $source.LastWriteTimeUtc # marks which game build this came from
}
Write-Host "Publicized $(@($stale).Count) file(s)."
