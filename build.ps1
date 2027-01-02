# Builds "APO Studio.exe" with the C# compiler that ships with Windows. Nothing to install.
param([string]$Out = "$PSScriptRoot\APO Studio.exe", [string[]]$Extra = @(), [string]$Main = 'ApoStudio.Program', [string]$Target = 'winexe')
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"; $src = "$PSScriptRoot\src"
$refs = 'System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Xaml.dll','System.Numerics.dll','System.Web.Extensions.dll','Microsoft.VisualBasic.dll','System.ServiceProcess.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','WPF\System.Speech.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\UIAutomationTypes.dll','System.Runtime.dll','System.Runtime.InteropServices.WindowsRuntime.dll' | ForEach-Object { "/r:$fw\$_" }
$refs += 'Media','Foundation','Storage' | ForEach-Object { "/r:$env:windir\System32\WinMetadata\Windows.$_.winmd" }
$files = @(Get-ChildItem "$src\*.cs" | ForEach-Object FullName) + $Extra
& "$fw\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:$Target /main:$Main /warn:3 "/out:$Out" "/win32manifest:$src\app.manifest" "/resource:$src\Theme.xaml,Theme.xaml" "/resource:$src\mic.dll,mic.dll" "/resource:$src\blend.dll,blend.dll" "/resource:$src\level.dll,level.dll" $(if (Test-Path "$src\app.ico") { "/win32icon:$src\app.ico" }) $refs $files
if ($LASTEXITCODE) { exit 1 }
"Built $Out"
