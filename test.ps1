param([string]$Pack="$PSScriptRoot/../ElKasha-Modpack/bin/pack.zip")
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
. ./build.ps1
& $compiler /nologo /target:exe /platform:x64 /codepage:65001 /main:Tests /out:bin/tests.exe /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Web.Extensions.dll /r:System.Management.dll /resource:release-public.xml,releaseKey Launcher.cs FirstLaunch.cs ModelPatches.cs Desktop.cs Updater.cs SteamSession.cs Art.cs Prompt.cs Diagnostics.cs Performance.cs Profiles.cs Monitor.cs Health.cs Tests.cs
if($LASTEXITCODE){throw "Test compilation failed"}
& ./bin/tests.exe $Pack
if($LASTEXITCODE){throw "Tests failed"}
