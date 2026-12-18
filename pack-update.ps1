# Prepare a pack for a separate update repository. No network access.
param(
    [Parameter(Mandatory)][string]$Zip,
    [Parameter(Mandatory)][ValidatePattern('^[\w.-]+$')][string]$Version,
    [Parameter(Mandatory)][string]$Destination
)
$ErrorActionPreference = 'Stop'
$file = Get-Item -LiteralPath $Zip
if ($file.Extension -ne '.zip' -or $file.Length -lt 1 -or $file.Length -gt 256MB) { throw 'Expected a ZIP of up to 256 MiB' }
$stream = $file.OpenRead()
try {
    $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
    $stream.Position = 0
    $updates = [IO.Directory]::CreateDirectory([IO.Path]::GetFullPath((Join-Path $Destination 'updates'))).FullName
    $manifest = @($Version, $hash)
    $name = Join-Path $updates "$hash.zip"
    if ($stream.Length -le 96MB) {
        [IO.File]::Copy($file.FullName, $name, $true)
    } else {
        $manifest += "bytes=$($stream.Length)"
        $buffer = New-Object byte[] (1MB)
        $index = 0
        while ($stream.Position -lt $stream.Length) {
            $index++
            $remaining = [Math]::Min([long]64MB, $stream.Length - $stream.Position)
            $out = [IO.File]::Create(('{0}.{1:000}' -f $name,$index))
            try {
                while ($remaining -gt 0) {
                    $n = $stream.Read($buffer, 0, [Math]::Min([long]$buffer.Length, $remaining))
                    if (!$n) { throw 'Unexpected end of ZIP' }
                    $out.Write($buffer, 0, $n)
                    $remaining -= $n
                }
            } finally { $out.Dispose() }
        }
    }
    $manifest | Set-Content -LiteralPath (Join-Path $Destination 'manifest.txt') -Encoding ascii
} finally { $stream.Dispose() }
