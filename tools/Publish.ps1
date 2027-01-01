param([switch]$SkipPublish)
$ErrorActionPreference='Stop'
Push-Location (Resolve-Path (Join-Path $PSScriptRoot '..'))
try {
    if(!$SkipPublish){
        rtk dotnet publish src/Desktop/EquityFlow.csproj -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=10.0.16 -p:PublishSingleFile=true -p:DebugType=None -o artifacts/win-x64
        if ($LASTEXITCODE -ne 0){throw 'Publishing failed.'}
    }
    & "$PSScriptRoot/Notices.ps1"
    if(!(Test-Path .tools/wix.exe)){
        rtk dotnet tool install wix --tool-path .tools --version 5.0.2
        if ($LASTEXITCODE -ne 0){throw 'Installing WiX failed.'}
    }
    rtk proxy .tools/wix.exe build installer/EquityFlow.wxs -arch x64 -intermediateFolder artifacts/obj -o artifacts/EquityFlow-Setup-x64.msi
    if($LASTEXITCODE -ne 0){throw 'Building the MSI failed.'}
    . "$PSScriptRoot/Checksums.ps1"
    Write-EquityFlowChecksums
} finally { Pop-Location }
