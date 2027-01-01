param([switch]$Checks)
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
Add-Type -AssemblyName System.Drawing
$b=New-Object Drawing.Bitmap 64,64
$g=[Drawing.Graphics]::FromImage($b)
$g.SmoothingMode='AntiAlias'
$g.Clear([Drawing.Color]::Transparent)
$g.FillEllipse([Drawing.Brushes]::White,1,1,62,62)
foreach($p in @(@(16,16),@(38,16),@(27,27),@(16,38),@(38,38))){$g.FillEllipse([Drawing.Brushes]::Black,$p[0],$p[1],10,10)}
$icon=[Drawing.Icon]::FromHandle($b.GetHicon())
$f=[IO.File]::Create("$PSScriptRoot\dice.ico")
$icon.Save($f)
$f.Dispose()
$g.Dispose()
$b.Dispose()
$flags=if($Checks){"/define:CHECKS"}else{"/define:RELEASE"}
& "$fx\csc.exe" $flags /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:dice.ico /resource:Layout.xaml,layout /resource:catalog.gz,worlds /resource:links.gz,links /resource:public.xml,pub /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:"$fx\WPF\PresentationCore.dll" /reference:"$fx\WPF\PresentationFramework.dll" /reference:"$fx\WPF\WindowsBase.dll" /reference:System.Xaml.dll '/out:VRC Random.exe' *.cs
if($LASTEXITCODE){throw "Build failed"}




