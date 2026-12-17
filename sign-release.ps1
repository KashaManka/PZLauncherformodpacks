$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$p=[Security.Cryptography.CspParameters]::new(24)
$p.KeyContainerName='PZLauncher.Release.2026'
$p.Flags=[Security.Cryptography.CspProviderFlags]::UseExistingKey
$key=[Security.Cryptography.RSACryptoServiceProvider]::new($p)
try {
 if($key.ToXmlString($false) -cne (Get-Content release-public.xml -Raw).Trim()){throw 'Wrong signing key'}
 $path=(Resolve-Path dist/PZLauncherSetup.exe).Path
 $version=[Diagnostics.FileVersionInfo]::GetVersionInfo($path).FileVersion
 $hash=(Get-FileHash $path -Algorithm SHA256).Hash
 $message=$version+"`n"+$hash
 $sig=$key.SignData([Text.Encoding]::ASCII.GetBytes($message),'SHA256')
 @($version,$hash,[Convert]::ToBase64String($sig)) | Set-Content dist/release.txt -Encoding ascii
} finally {$key.Dispose()}
