param([string]$Product,[string]$Legacy,[string]$Embedded)
$ErrorActionPreference='Stop'
if (!$Product) { $Product=Join-Path $PSScriptRoot '..\bin\Side.Taskbar.exe' }
$work=Join-Path $PSScriptRoot ('..\bin\replies-'+[guid]::NewGuid().ToString('N'))
New-Item -Path $work -ItemType Directory | Out-Null
$target=Join-Path $work 'Side.Taskbar.exe'
Copy-Item -LiteralPath $Product -Destination $target
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$runner=Join-Path $work 'ShelfChecks.exe'
& $compiler /nologo /target:exe /platform:x64 /codepage:65001 /utf8output /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll ("/reference:"+$target) ("/out:"+$runner) (Join-Path $PSScriptRoot 'Replies.cs')
if ($LASTEXITCODE -ne 0) {throw 'Compilation failed'}
# Only file metadata is read from the outer executable. All pipe peers are scratch copies.
$cases=@(
    @('legacy','','Tabbed Start 2.0.0.0','2.0.0.0'),
    @('embedded','Tabbed.Start:show-v2;side-v1','Tabbed Start 2.0.0.0','2.0.0.0'),
    @('partial','Tabbed.Start:show-v2','Tabbed Start 2.0.0.0','2.0.0.0'),
    @('wrong','Tabbed.Start:show-v2;side-v2','Tabbed Start 2.0.0.0','2.0.0.0'),
    @('space','Tabbed.Start:show-v2; side-v1','Tabbed Start 2.0.0.0','2.0.0.0'),
    @('foreign','Tabbed.Start:show-v2;side-v1','Other','2.0.0.0'),
    @('major','Tabbed.Start:show-v2;side-v1','Tabbed Start 1.0','1.0.0.0')
)
foreach($case in $cases){
    $name,$capability,$productName,$version=$case
    $file=Join-Path $work "$name.exe"
    $source=Join-Path $work "$name.cs"
    $code='using System.Reflection;[assembly:AssemblyProduct("'+$productName+'")][assembly:AssemblyFileVersion("'+$version+'")][assembly:AssemblyDescription("'+$capability+'")] class Stub{static void Main(){}}'
    [IO.File]::WriteAllText($source,$code)
    & $compiler /nologo /target:winexe ("/out:"+$file) $source
    if($LASTEXITCODE){throw 'Could not build test metadata'}
    $mode=if($name -in 'legacy','embedded'){$name}else{'reject'}
    & $runner (Join-Path $work "fixture-$name") $file $mode
    if($LASTEXITCODE){throw "Reply checks failed for $name"}
}
foreach($mode in 'legacy','embedded'){
    $file=if($mode -eq 'legacy'){$Legacy}else{$Embedded}
    if(!$file){continue}
    & $runner (Join-Path $work "package-$mode") (Resolve-Path -LiteralPath $file).Path $mode
    if($LASTEXITCODE){throw "Package check failed for $mode"}
}
