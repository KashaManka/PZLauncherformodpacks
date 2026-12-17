$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
New-Item bin -ItemType Directory -Force | Out-Null
$compiler="$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
& $compiler /nologo /target:winexe /platform:x64 /codepage:65001 /out:bin/ElKasha.exe /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll Launcher.cs
if($LASTEXITCODE){throw "Build failed"}
