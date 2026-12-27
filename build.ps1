#requires -Version 5.1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path $csc)) { throw "Cannot find the .NET Framework 4.x compiler: $csc" }

$outDir = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$exe = Join-Path $outDir 'LightPPT.exe'
$sources = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName }

$refs = @(
    'System.dll',
    'System.Core.dll',
    'System.Xml.dll',
    'System.Xml.Linq.dll',
    'System.Xaml.dll',
    'System.IO.Compression.dll',
    'System.IO.Compression.FileSystem.dll',
    'System.Drawing.dll',
    'System.Windows.Forms.dll'
) | ForEach-Object { Join-Path $fw $_ }
$refs += @(
    (Join-Path $fw 'WPF\WindowsBase.dll'),
    (Join-Path $fw 'WPF\PresentationCore.dll'),
    (Join-Path $fw 'WPF\PresentationFramework.dll'),
    (Join-Path $fw 'WPF\UIAutomationProvider.dll'),
    (Join-Path $fw 'WPF\UIAutomationTypes.dll')
)

$arguments = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/debug-',
    '/utf8output',
    '/codepage:65001',
    ('/out:' + $exe),
    ('/win32icon:' + (Join-Path $root 'assets\app.ico')),
    ('/win32manifest:' + (Join-Path $root 'assets\app.manifest')),
    ('/resource:' + (Join-Path $root 'assets\theme1.xml') + ',LightPPT.Resources.theme1.xml')
)
foreach ($r in $refs) { $arguments += ('/reference:' + $r) }
$arguments += $sources

Write-Host 'Compiling LightPPT.exe ...'
& $csc @arguments
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit code $LASTEXITCODE)" }
$info = Get-Item $exe
Write-Host ("OK  {0}  ({1:N0} bytes)" -f $info.FullName, $info.Length)
