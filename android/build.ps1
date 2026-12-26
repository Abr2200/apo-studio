# Builds the Android remote without Gradle. Needs a JDK (17 or newer) and Android's build-tools and platform folders.
param([Parameter(Mandatory)][string]$Jdk, [Parameter(Mandatory)][string]$Tools, [Parameter(Mandatory)][string]$Platform, [Parameter(Mandatory)][string]$Key, [Parameter(Mandatory)][string]$PassFile, [string]$Out = "$PSScriptRoot\..\APO-Studio-Remote.apk")
# Key: the signing key. Phones only accept updates signed with the same one. Keep it and its password file out of the repository.
$ErrorActionPreference = 'Stop'; $env:JAVA_HOME = $Jdk; $env:PATH = "$Jdk\bin;$env:PATH"; $jar = "$Platform\android.jar"; $tmp = Join-Path $env:TEMP ("apo-apk-" + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory "$tmp\c", "$tmp\d" | Out-Null
function Step($what) { if ($LASTEXITCODE) { throw "$what failed" } }
try {
    & "$Tools\aapt2.exe" compile --dir "$PSScriptRoot\res" -o "$tmp\res.zip"; Step 'Resources'
    & "$Tools\aapt2.exe" link -I $jar --manifest "$PSScriptRoot\AndroidManifest.xml" -o "$tmp\a.apk" "$tmp\res.zip"; Step 'Link'
    & "$Jdk\bin\javac.exe" -nowarn -Xlint:-options -encoding UTF-8 -source 8 -target 8 -bootclasspath $jar -d "$tmp\c" (Get-ChildItem "$PSScriptRoot\src" -Recurse -Filter *.java | ForEach-Object FullName); Step 'Java'
    & "$Jdk\bin\java.exe" -cp "$Tools\lib\d8.jar" com.android.tools.r8.D8 --release --min-api 23 --lib $jar --output "$tmp\d" (Get-ChildItem "$tmp\c" -Recurse -Filter *.class | ForEach-Object FullName); Step 'Dex'
    Add-Type -AssemblyName System.IO.Compression.FileSystem; $z = [IO.Compression.ZipFile]::Open("$tmp\a.apk", 'Update'); [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, "$tmp\d\classes.dex", 'classes.dex'); $z.Dispose()
    & "$Tools\zipalign.exe" -f 4 "$tmp\a.apk" "$tmp\b.apk"; Step 'Align'
    & "$Jdk\bin\java.exe" -jar "$Tools\lib\apksigner.jar" sign --ks $Key --ks-pass "file:$PassFile" --out $Out "$tmp\b.apk"; Step 'Sign'; Remove-Item "$Out.idsig" -ErrorAction SilentlyContinue; "Built $Out"
} finally { Remove-Item -Recurse -Force $tmp }
