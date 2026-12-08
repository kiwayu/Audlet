# Downloads the BASS audio libraries (x64) into lib\bass\. Run once after cloning.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'lib\bass'
New-Item -ItemType Directory -Force $out | Out-Null
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('bass-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $tmp | Out-Null
$packages = @(
  @{ zip = 'bass24.zip';     dll = 'bass.dll';     sha256 = '3a03ec9a33d0f4f9d167660da51c8bb1432e8977496995455ab137277d69636e' },
  @{ zip = 'bass_fx24.zip';  dll = 'bass_fx.dll';  sha256 = 'a4baf602865941963127acb15ed12627d108189f99c2757970432ae7da0366cd'; url = 'https://www.un4seen.com/files/z/0/bass_fx24.zip' },
  @{ zip = 'bassflac24.zip'; dll = 'bassflac.dll'; sha256 = '147280210f62a80e52094e1822e73a16fd3b1a8c9c857c24dcca7dcfcb4ffa14' },
  @{ zip = 'bassopus24.zip'; dll = 'bassopus.dll'; sha256 = 'fbf00bbc186acb7f9dcf9e0ea2ae0109741074082f2d4d3aa38c2d603942c7c7' },
  @{ zip = 'basswv24.zip';   dll = 'basswv.dll';   sha256 = '813801639bb140fa8f6baa8aa03aeac47225e1e876fe943367f91c38f79c1eca' }
)
foreach ($p in $packages) {
  $zip = Join-Path $tmp $p.zip
  $url = if ($p.url) { $p.url } else { "https://www.un4seen.com/files/" + $p.zip }
  Invoke-WebRequest -Uri $url -OutFile $zip
  # Un4seen replaces these zips in place for each new build, so a new build stops here until it is checked and its hash pinned.
  $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
  if ($hash -ne $p.sha256) { throw "$($p.zip) does not match its pinned SHA-256 (it is $hash). Check the new build, then update the hash in this script." }
  $dir = Join-Path $tmp ([IO.Path]::GetFileNameWithoutExtension($p.zip))
  Expand-Archive -Path $zip -DestinationPath $dir -Force
  $dll = Get-ChildItem -Path $dir -Recurse -Filter $p.dll | Where-Object { $_.FullName -match 'x64' } | Select-Object -First 1
  if (-not $dll) { throw "x64 $($p.dll) not found in $($p.zip)" }
  Copy-Item $dll.FullName (Join-Path $out $p.dll) -Force
  Write-Host "Installed $($p.dll)"
}
Remove-Item $tmp -Recurse -Force
