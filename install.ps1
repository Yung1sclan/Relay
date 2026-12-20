param([switch]$Remove)
$ErrorActionPreference='Stop'
$apps=Join-Path $PSScriptRoot Apps
$shell=New-Object -ComObject WScript.Shell
$names=@('Relay')
foreach($name in $names){
 $target=Join-Path $apps "$name\$name.exe"
 $previous=Join-Path $apps "$name.exe"
 if(!$Remove -and !(Test-Path -LiteralPath $target)){throw "Build $name first"}
 foreach($folder in [Environment]::GetFolderPath('DesktopDirectory'),[Environment]::GetFolderPath('Programs')){
  $path=Join-Path $folder "$name.lnk"
  $link=$shell.CreateShortcut($path)
  if($link.TargetPath -and $link.TargetPath -notin @($target,$previous)){Write-Warning "Skipped existing $path";continue}
  if($Remove){
   if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
  }else{
   $link.TargetPath=$target
   $link.WorkingDirectory=Split-Path -Parent $target
   $link.IconLocation="$target,0"
   $link.Save()
   if($shell.CreateShortcut($path).TargetPath -ne $target){throw "Shortcut failed $name"}
  }
 }
}
