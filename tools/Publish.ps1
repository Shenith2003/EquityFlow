param(
    [switch]$SkipPublish,
    [string]$CertificateThumbprint,
    [uri]$TimestampServer,
    [string]$SignToolPath
)
$ErrorActionPreference='Stop'
Push-Location (Resolve-Path (Join-Path $PSScriptRoot '..'))
try {
    $version = ([xml](Get-Content -LiteralPath Directory.Build.props -Raw)).Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a three-part MSI version in Directory.Build.props.' }
    $sign = $PSBoundParameters.ContainsKey('CertificateThumbprint') -or $PSBoundParameters.ContainsKey('TimestampServer') -or $PSBoundParameters.ContainsKey('SignToolPath')
    if ($sign) {
        . "$PSScriptRoot/Signing.ps1"
        Confirm-EquityFlowSigner $CertificateThumbprint $TimestampServer
        $tool = Find-EquityFlowSignTool $SignToolPath
    } else {
        Write-Output 'Unsigned local build. No code signing certificate was selected.'
    }
    if(!$SkipPublish){
        rtk dotnet publish src/Desktop/EquityFlow.csproj -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=10.0.16 -p:PublishSingleFile=true -p:DebugType=None -o artifacts/win-x64
        if ($LASTEXITCODE -ne 0){throw 'Publishing failed.'}
    }
    $exe = (Resolve-Path -LiteralPath artifacts/win-x64/EquityFlow.exe).Path
    $actual = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion.Split('+')[0]
    if ($actual -ne $version) { throw "EXE version $actual differs from package version $version. Publish the executable again." }
    & "$PSScriptRoot/Notices.ps1"
    if(!(Test-Path .tools/wix.exe)){
        rtk dotnet tool install wix --tool-path .tools --version 5.0.2
        if ($LASTEXITCODE -ne 0){throw 'Installing WiX failed.'}
    }
    . "$PSScriptRoot/../installer/WizardAssets.ps1"
    $art = Join-Path $PWD 'artifacts/obj/wizard'
    New-EquityFlowWizardAssets $art
    $extension = Get-EquityFlowUiExtension
    if ($sign) { Set-EquityFlowSignature $tool $CertificateThumbprint $TimestampServer $exe }
    rtk proxy .tools/wix.exe build installer/EquityFlow.wxs installer/Wizard.wxs installer/Wizard.en-us.wxl -culture en-US -arch x64 -ext $extension -d "Art=$art" -d "EquityFlowVersion=$version" -intermediateFolder artifacts/obj -o artifacts/EquityFlow-Setup-x64.msi
    if($LASTEXITCODE -ne 0){throw 'Building the MSI failed.'}
    if ($sign) { Set-EquityFlowSignature $tool $CertificateThumbprint $TimestampServer (Resolve-Path -LiteralPath artifacts/EquityFlow-Setup-x64.msi).Path }
    . "$PSScriptRoot/Checksums.ps1"
    Write-EquityFlowChecksums
} finally { Pop-Location }
