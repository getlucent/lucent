param([switch]$Live)
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot ("..\release\update-test-"+[Guid]::NewGuid().ToString('N'))
New-Item $root -ItemType Directory|Out-Null
Copy-Item "$PSScriptRoot/../source/Updates.cs","$PSScriptRoot/../source/StableUpdate.cs","$PSScriptRoot/../source/WindowEdges.cs","$PSScriptRoot/../source/update-public.xml","$PSScriptRoot/StableUpdateTests.cs" $root
Push-Location $root
try{
 $rsa=[Security.Cryptography.RSACryptoServiceProvider]::new(2048,[Security.Cryptography.CspParameters]::new(24))
 $rsa.PersistKeyInCsp=$false
 [IO.File]::WriteAllText("$root/test-public.xml",$rsa.ToXmlString($false))
 $fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
 foreach($variant in 'old','new'){
  & "$fw/csc.exe" /nologo /target:exe /platform:x64 "/out:$variant.exe" "/define:UPDATE_TEST;$($variant.ToUpperInvariant())" /resource:test-public.xml,Lucent.UpdateKey /r:System.Web.Extensions.dll "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\System.Xaml.dll" *.cs
  if($LASTEXITCODE){throw "Compilation failed"}
 }
 $payload="lucent-stable-x64|1.1226.2.8|$((Get-Item new.exe).Length)|$((Get-FileHash new.exe).Hash)"
 $sig=[Convert]::ToBase64String($rsa.SignData([Text.Encoding]::ASCII.GetBytes($payload),'SHA256'))
 [IO.File]::WriteAllText("$root/test.txt","$payload|$sig")
 .\old.exe local
 if($LASTEXITCODE){throw 'Local updater check failed'}
 if($Live){.\old.exe live;if($LASTEXITCODE){throw 'Feed verification failed'}}
}finally{Pop-Location;if($rsa){$rsa.Dispose()}}
