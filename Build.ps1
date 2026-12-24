param(
  [string]$Refs = (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8'),
  [string]$PresentMon = '',
  [switch]$Test
)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$out=Join-Path $PWD 'out'
[IO.Directory]::CreateDirectory((Join-Path $out 'componenti')) | Out-Null
$pm=Join-Path $out 'componenti/PresentMon-2.6.1-x64.exe'
$pin='809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A'
if ($PresentMon) {Copy-Item -LiteralPath $PresentMon -Destination $pm -Force}
elseif (!(Test-Path -LiteralPath $pm)) {
    Invoke-WebRequest 'https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe' -OutFile $pm
}
if ((Get-FileHash -LiteralPath $pm -Algorithm SHA256).Hash -ne $pin) {throw 'PresentMon hash mismatch'}
$refsManaged=[Microsoft.CodeAnalysis.MetadataReference[]]@('mscorlib','System','System.Core','System.Windows.Forms','System.Drawing'|ForEach-Object{
 [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $Refs ($_+'.dll')))
})
function Build-Managed([string[]]$files,[string]$name,[string]$main,[bool]$qa=$false,[string]$extra=''){
 $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
  foreach($f in $files){
   $source=[IO.File]::ReadAllText((Join-Path $PWD $f))
   if($qa){$source="#define QA" + [char]10 + $source}
   [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
  }
  if($extra){[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($extra)}
 )
 $kind=if($qa){[Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication}else{[Microsoft.CodeAnalysis.OutputKind]::WindowsApplication}
 $opt=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new($kind).WithPlatform([Microsoft.CodeAnalysis.Platform]::X64).WithMainTypeName($main).WithDeterministic($true).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
 $c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(($name -replace '[^a-zA-Z]',''),$trees,$refsManaged,$opt)
 $stream=[IO.File]::Create((Join-Path $out $name))
 try{$res=$c.Emit($stream);$res.Diagnostics|ForEach-Object{$_.ToString()};if(!$res.Success){throw 'Build failed'}}finally{$stream.Dispose()}
}
$core=@('src/Engine.cs','src/Metrics.cs','src/Observer.cs','src/ChangeLog.cs','src/DeviceInfo.cs','src/Drive.cs','src/Ui.cs')
Build-Managed $core 'ACR Pilot.exe' 'Rislo.Pilot'
$items=@((Join-Path $out 'ACR Pilot.exe'),$pm,(Join-Path $PWD 'third-party/LICENZA-PresentMon.txt'),(Join-Path $PWD 'docs/GUIDA.txt'))
$hashes=($items|ForEach-Object{'"'+(Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash+'"'}) -join ','
$payload=($items|ForEach-Object{'System.Convert.FromBase64String("'+[Convert]::ToBase64String([IO.File]::ReadAllBytes($_))+'")'}) -join ','
$embedded="namespace Rislo {internal static class Payload {public static string[] Hashes=new string[]{"+$hashes+"};public static byte[][] Files(){return new byte[][]{"+$payload+"};}}}"
Build-Managed @('setup/Install.cs') 'ACR-Pilot-Setup-0.4.0-rc3.exe' 'Rislo.Install' $false $embedded
if($Test){
 Build-Managed ($core+@('setup/Install.cs','tests/Tests.cs','tests/MoreTests.cs','tests/ChangeTests.cs','tests/DeviceTests.cs')) 'Tests.exe' 'Tests' $true $embedded
 Push-Location $out
 try{
    if($IsWindows){& ./Tests.exe}else{& mono ./Tests.exe}
    if($LASTEXITCODE -ne 0){throw 'Test failure'}
 }finally{Pop-Location}
}
Get-FileHash -LiteralPath (Join-Path $out 'ACR-Pilot-Setup-0.4.0-rc3.exe') -Algorithm SHA256
