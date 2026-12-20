$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet publish './Relay.csproj' -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:UseSharedCompilation=false -p:DebugType=None -o bin/portable
    if ($LASTEXITCODE) { throw 'Publish failed' }
    Copy-Item -LiteralPath 'bin/portable/Relay.exe' -Destination 'bin/Relay.exe' -Force
    Get-FileHash 'bin/Relay.exe' -Algorithm SHA256
} finally {
    Pop-Location
}
