$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$env:DOTNET_CLI_HOME=$PSScriptRoot
$env:DOTNET_NOLOGO=1
$names=@('Relay')
foreach($name in $names){
 dotnet build -c Release -p:UseSharedCompilation=false "-p:AssemblyName=$name" "-p:BaseIntermediateOutputPath=obj/PerApp/$name/" -o "Apps/$name"
 if($LASTEXITCODE){throw "$name failed"}
}
