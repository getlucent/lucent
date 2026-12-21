# Run in PowerShell on Windows. No credentials or private keys in the output.
param([switch]$Initialize,[string]$Build)
$ErrorActionPreference='Stop'
if($Initialize -eq [bool]$Build){throw 'Use either -Initialize or -Build <standalone exe>'}
$params=New-Object System.Security.Cryptography.CspParameters(24)
$params.KeyContainerName='Lucent.Update.Stable.v1'
$params.Flags=[Security.Cryptography.CspProviderFlags]::UseNonExportableKey
$pin=Join-Path $PSScriptRoot 'update-public.xml'
if(!$Initialize -or (Test-Path $pin)){$params.Flags=[Security.Cryptography.CspProviderFlags]::UseExistingKey}
$key=[Security.Cryptography.RSACryptoServiceProvider]::new(3072,$params)
try{
 $public=$key.ToXmlString($false)
 if(!(Test-Path $pin)){[IO.File]::WriteAllText($pin,$public)}
 if([IO.File]::ReadAllText($pin) -cne $public){throw 'Signing key mismatch'}
 $version='0.0.0.0';$size=0;$hash='0'*64
 if($Build){
  $file=Get-Item -LiteralPath $Build
  $assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($file.FullName))
  if($assembly.GetManifestResourceNames() -notcontains 'Lucent.UpdateKey'){throw 'Only stable standalone Lucent builds may be signed'}
  $reader=[IO.StreamReader]::new($assembly.GetManifestResourceStream('Lucent.UpdateKey'))
  try{if($reader.ReadToEnd() -cne $public){throw 'Binary pins another key'}}finally{$reader.Dispose()}
  $version=$assembly.GetName().Version.ToString(4)
  if($file.Length -gt 25000000){throw 'Build exceeds update size limit'}
  $size=$file.Length;$hash=(Get-FileHash $file.FullName -Algorithm SHA256).Hash
 }
 $out=Join-Path $PSScriptRoot ("..\release\feed-"+$version)
 New-Item -ItemType Directory -Force -Path $out|Out-Null
 $out=(Resolve-Path $out).Path
 if($Build){Copy-Item -LiteralPath $file.FullName -Destination "$out/lucent-$version.exe"}
 $payload="lucent-stable-x64|$version|$size|$hash"
 $sig=[Convert]::ToBase64String($key.SignData([Text.Encoding]::ASCII.GetBytes($payload),'SHA256'))
 [IO.File]::WriteAllText("$out/stable.txt","$payload|$sig")
 [IO.File]::WriteAllLines("$out/_headers",@('/stable.txt','  Cache-Control: no-store','/*','  X-Content-Type-Options: nosniff'))
 Compress-Archive -Path "$out/stable.txt","$out/_headers" -DestinationPath "$out.zip" -Force
 if($Build){Compress-Archive -Path "$out/lucent-$version.exe" -DestinationPath "$out.zip" -Update}
 Write-Output "$out.zip"
}finally{$key.Dispose()}