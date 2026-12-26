# Builds src\mic.dll from mic.c. Needs Visual Studio's C++ tools. The built file is in the repository, so building the app itself needs nothing extra.
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"; $vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio C++ tools not found' }
$tmp = Join-Path $env:TEMP ("apo-mic-" + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $tmp | Out-Null
$cl = "cl /nologo /O2 /fp:precise /W4 /GS- /Gs1000000 /Brepro `"$PSScriptRoot\mic.c`" /Fo`"$tmp\\`" /Fe`"$PSScriptRoot\..\src\mic.dll`" /LD /link /NODEFAULTLIB /ENTRY:DllMain /Brepro /IMPLIB:`"$tmp\mic.lib`" kernel32.lib"
cmd /c "`"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && $cl"; $code = $LASTEXITCODE; Remove-Item -Recurse -Force $tmp; exit $code
