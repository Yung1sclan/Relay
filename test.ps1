$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$failed=@()
New-Item -Type Directory -Force Tests | Out-Null
$names=@('Relay')
foreach($name in $names){
 $p=Start-Process -WindowStyle Hidden -FilePath "$PWD\Apps\$name\$name.exe" -ArgumentList '--test' -WorkingDirectory "$PWD" -PassThru
 if(!$p.WaitForExit(60000)){throw "$name timed out"}
 $result = Get-ChildItem Tests -Directory -Filter "$name-*" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
 "$name exit $($p.ExitCode)"
 if($p.ExitCode -ne 0){$failed+=$name; Get-Content "$($result.FullName)\$name.error" -ErrorAction Continue}
 else{Get-Content "$($result.FullName)\$name.log"}
}

if($failed.Count){throw "Tests failed for $failed"}
