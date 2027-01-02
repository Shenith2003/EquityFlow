$ErrorActionPreference = 'Stop'
$assets = Get-Content src/Desktop/obj/project.assets.json -Raw -Encoding utf8 | ConvertFrom-Json
$packages = $assets.packageFolders.PSObject.Properties.Name | Select-Object -First 1
$result = [Text.StringBuilder]::new()
[void]$result.AppendLine("EquityFlow - third-party software notices")
[void]$result.AppendLine("Versions resolved for this build. Package copyright, project and license metadata follow.")
foreach($pair in $assets.libraries.PSObject.Properties){
    $lib = $pair.Value
    if($lib.type -ne 'package'){continue}
    $folder = Join-Path $packages $lib.path
    $nuspec = Get-ChildItem $folder -Filter *.nuspec | Select-Object -First 1
    [xml]$xml = Get-Content -LiteralPath $nuspec.FullName -Raw -Encoding utf8
    $m = $xml.package.metadata
    [void]$result.AppendLine("`r`n$($pair.Name)  [$($m.license.InnerText)]")
    [void]$result.AppendLine("$($m.authors)  $($m.copyright)  $($m.projectUrl)")
    foreach($file in (Get-ChildItem -LiteralPath $folder -File | Where-Object { $_.Name -match '^(licen[sc]e|third.?party.?notices)(\.txt|\.md)?$' })){
        [void]$result.AppendLine([IO.File]::ReadAllText($file.FullName))
    }
}
[void]$result.AppendLine("The following MIT license applies to the MIT packages above. Copyright remains with the respective authors.")
foreach($runtime in 'microsoft.netcore.app.runtime.win-x64','microsoft.windowsdesktop.app.runtime.win-x64'){
    $dir = Join-Path $packages "$runtime/10.0.16"
    if(!(Test-Path $dir)){throw "Missing runtime notices in $dir"}
    foreach($file in (Get-ChildItem -LiteralPath $dir -File | Where-Object { $_.Name -match '^(license|third-party-notices)(\.txt)?$' })){
        [void]$result.AppendLine([IO.File]::ReadAllText($file.FullName))
    }
}
[void]$result.AppendLine((Get-Content installer/Apache-2.0.txt -Raw -Encoding utf8))
# The Windows SDK is restored as a targeting pack outside the package list.
# Its two runtime assemblies are bundled in the self-contained executable.
$sdk = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies |
    Where-Object { $_.name -eq 'Microsoft.Windows.SDK.NET.Ref' } | Select-Object -First 1
if ($sdk.version -notmatch '^\[([0-9.]+),\s*\1\]$') { throw 'Missing resolved Windows SDK targeting pack version.' }
$sdkVersion = $Matches[1]
$sdkLicense = 'https://aka.ms/WinSDKLicenseURL'
$nuspec = Join-Path $packages "microsoft.windows.sdk.net.ref/$sdkVersion/microsoft.windows.sdk.net.ref.nuspec"
if (Test-Path -LiteralPath $nuspec) {
    [xml]$sdkXml = Get-Content -LiteralPath $nuspec -Raw -Encoding utf8
    if ($sdkXml.package.metadata.licenseUrl) { $sdkLicense = $sdkXml.package.metadata.licenseUrl }
}
[void]$result.AppendLine("`r`nMicrosoft.Windows.SDK.NET.Ref/$sdkVersion  [$sdkLicense]")
[void]$result.AppendLine("Microsoft.Windows.SDK.NET.dll and WinRT.Runtime.dll. Copyright Microsoft Corporation. All rights reserved.")
[IO.File]::WriteAllText((Join-Path $PWD 'artifacts/win-x64/THIRD-PARTY-NOTICES.txt'),$result.ToString())
