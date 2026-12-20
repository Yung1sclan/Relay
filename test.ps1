$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$failed=@()
New-Item -Type Directory -Force Tests | Out-Null
$names=@('Relay')
foreach($name in $names){
 $p=Start-Process -WindowStyle Hidden -FilePath "$PWD\Apps\$name\$name.exe" -ArgumentList '--test' -WorkingDirectory "$PWD\Tests" -PassThru
 if(!$p.WaitForExit(60000)){throw "$name timed out"}
 "$name exit $($p.ExitCode)"
 if($p.ExitCode -ne 0){$failed+=$name; Get-Content "Tests\$name.error" -ErrorAction Continue}
 else{Get-Content "Tests\$name.log"}
}

if($failed.Count){throw "Tests failed for $failed"}
