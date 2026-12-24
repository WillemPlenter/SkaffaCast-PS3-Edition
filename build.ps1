param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$dest = Join-Path $PSScriptRoot 'SkaffaCast.exe'
if ($Test) { $dest= Join-Path $PSScriptRoot 'SkaffaCastTests.exe'; $opt='/define:TEST' } else { $opt='/define:RELEASE' }
& "$framework\csc.exe" /nologo $opt /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:SkaffaCast.ico /win32manifest:app.manifest /resource:SkaffaCast.ico,SkaffaCast.ico /resource:Main.xaml,Main.xaml /resource:Languages.txt,Languages.txt /resource:logo.png,logo.png /resource:SkaffaCast.png,SkaffaCast.png "/lib:$framework\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Windows.Forms.dll,System.Xml.Linq.dll,System.Drawing.dll,System.Net.Http.dll,System.IO.Compression.dll,System.IO.Compression.FileSystem.dll,System.Runtime.Serialization.dll /out:$dest *.cs
if ($LASTEXITCODE) { throw 'Bouwen mislukt' }

