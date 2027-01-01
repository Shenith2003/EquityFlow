param([switch]$RequireSignature,[string]$SignToolPath)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/Checksums.ps1"
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$package = Join-Path $root 'artifacts\EquityFlow-Setup-x64.msi'
$output = Join-Path $root ('artifacts\admin-' + [guid]::NewGuid().ToString('N'))
if(!(Test-Path -LiteralPath $package)){throw "Run the publish script first."}
if ($RequireSignature) {
    . "$PSScriptRoot/Signing.ps1"
    $tool = Find-EquityFlowSignTool $SignToolPath
    Confirm-EquityFlowSignature $tool $package
    Confirm-EquityFlowSignature $tool (Join-Path $root 'artifacts\win-x64\EquityFlow.exe')
}
# Administrative extraction verifies the embedded cabinet without registering the app.
$log = Join-Path $root 'artifacts\verify-msi.log'
$argsList = @('/a', ('"' + $package + '"'), '/qn', ('TARGETDIR="' + $output + '"'), '/L*v', ('"' + $log + '"'))
$proc = Start-Process -FilePath 'msiexec.exe' -ArgumentList $argsList -Wait -PassThru -WindowStyle Hidden
if($proc.ExitCode -ne 0){throw "msiexec exited with $($proc.ExitCode). Review $log"}
foreach($source in 'artifacts\win-x64\EquityFlow.exe','artifacts\win-x64\THIRD-PARTY-NOTICES.txt','docs\UserGuide.md'){
    $name = [IO.Path]::GetFileName($source)
    $payload = @(Get-ChildItem -LiteralPath $output -Recurse -File -Filter $name)
    if($payload.Count -ne 1){throw "Unexpected MSI entries for $name"}
    $before = Get-EquityFlowChecksum (Join-Path $root $source)
    $after = Get-EquityFlowChecksum $payload[0].FullName
    if($before -ne $after){throw "Unexpected MSI contents for $name"}
    Write-Output "$name verified $before"
}
Write-Output "Administrative image verified at $output"
