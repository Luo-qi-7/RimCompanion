param([string]$GamePath = 'D:\SteamLibrary\steamapps\common\RimWorld')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dev = 'E:\0deepseek隔离工作区\ai-rimworld\Mods\AICoopCompanion\Development'
$compiler = Join-Path $dev 'packages\compilers\tasks\net472\csc.exe'
$harmony = Join-Path $dev 'packages\harmony\lib\net472\0Harmony.dll'
$fw = Join-Path $dev 'packages\net471\build\.NETFramework\v4.7.1'
$managed = Join-Path $GamePath 'RimWorldWin64_Data\Managed'
$refs = @(
  (Join-Path $managed 'Assembly-CSharp.dll'),
  (Join-Path $managed 'UnityEngine.CoreModule.dll'),
  (Join-Path $managed 'UnityEngine.IMGUIModule.dll'),
  (Join-Path $managed 'UnityEngine.TextRenderingModule.dll'),
  (Join-Path $managed 'UnityEngine.InputLegacyModule.dll'),
  (Join-Path $managed 'UnityEngine.JSONSerializeModule.dll'),
  (Join-Path $managed 'netstandard.dll'),
  $harmony,
  (Join-Path $fw 'mscorlib.dll'),
  (Join-Path $fw 'System.dll'),
  (Join-Path $fw 'System.Core.dll'),
  (Join-Path $fw 'System.Xml.dll')
)
foreach ($p in @($compiler) + $refs) { if (-not (Test-Path -LiteralPath $p)) { throw "Missing: $p" } }
$out = Join-Path $root '1.6\Assemblies\RimCompanion.dll'
$sources = Get-ChildItem (Join-Path $root 'Source') -Filter '*.cs' | ForEach-Object FullName
$args = @('/noconfig','/target:library','/langversion:latest',('/out:'+$out))
$args += $refs | ForEach-Object { '/reference:'+$_ }
$args += $sources
& $compiler @args
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Built $out"
