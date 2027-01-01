param([switch]$Init,[string]$Target="$env:LOCALAPPDATA\VRC Random\Releases")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Security
$keyDir=Join-Path $env:LOCALAPPDATA 'VRC Random Publisher'
$keyPath=Join-Path $keyDir 'private.dpapi'
$public=Join-Path $PSScriptRoot 'public.xml'
$rsa=[Security.Cryptography.RSACryptoServiceProvider]::new(3072)
$rsa.PersistKeyInCsp=$false
try {
 if($Init -and !(Test-Path -LiteralPath $keyPath)){
  if(Test-Path -LiteralPath $public){throw 'Public key exists. Do not rotate it unintentionally.'}
  [IO.Directory]::CreateDirectory($keyDir)|Out-Null
  $sealed=[Security.Cryptography.ProtectedData]::Protect($rsa.ExportCspBlob($true),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
  [IO.File]::WriteAllBytes($keyPath,$sealed)
 }
 $rsa.ImportCspBlob([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyPath),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser))
 if($Init -and !(Test-Path -LiteralPath $public)){[IO.File]::WriteAllText($public,$rsa.ToXmlString($false))}
 if([IO.File]::ReadAllText($public).Trim() -ne $rsa.ToXmlString($false)){throw 'Key mismatch'}
 if(!$Init){
  $file=Join-Path $PSScriptRoot 'VRC Random.exe'
  $v=[Reflection.AssemblyName]::GetAssemblyName($file).Version.ToString()
  $hash=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
  $msg=[Text.Encoding]::ASCII.GetBytes("VRC-Random|$v|$hash")
  $sig=[Convert]::ToBase64String($rsa.SignData($msg,'SHA256'))
  [IO.Directory]::CreateDirectory($Target)|Out-Null
  $dest=Join-Path $Target "VRC-Random.exe"
  [IO.File]::Copy($file,$dest,$true)
  $manifest=Join-Path $Target 'latest.json'
  [IO.File]::WriteAllText($manifest+'.tmp',(@{version=$v;sha256=$hash;signature=$sig}|ConvertTo-Json -Compress))
  if([IO.File]::Exists($manifest)){[IO.File]::Replace($manifest+'.tmp',$manifest,$manifest+'.bak')}else{[IO.File]::Move($manifest+'.tmp',$manifest)}
  "Signed $v"
 }
} finally {$rsa.Dispose()}

