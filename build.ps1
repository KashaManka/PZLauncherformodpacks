$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item bin,dist -ItemType Directory -Force | Out-Null
$compiler="$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
& $compiler /nologo /target:winexe /define:ICON /out:bin/art.exe Art.cs
if($LASTEXITCODE){throw "Icon failed"}
if((Start-Process bin/art.exe -WindowStyle Hidden -Wait -PassThru).ExitCode){throw "Icon failed"}
$opts='/nologo','/target:winexe','/platform:x64','/codepage:65001','/win32icon:bin/app.ico'
& $compiler @opts /out:bin/ElKasha.exe /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Web.Extensions.dll /r:System.Management.dll /resource:release-public.xml,releaseKey Launcher.cs FirstLaunch.cs ModelPatches.cs Desktop.cs Updater.cs SteamSession.cs Art.cs Prompt.cs Diagnostics.cs Performance.cs Profiles.cs Monitor.cs Health.cs
if($LASTEXITCODE){throw "Build failed"}
& $compiler @opts /out:dist/PZLauncherSetup.exe /resource:bin/ElKasha.exe,launcher Setup.cs Art.cs Prompt.cs
if($LASTEXITCODE){throw "Setup failed"}
Copy-Item bin/ElKasha.exe dist/ElKasha.exe -Force
