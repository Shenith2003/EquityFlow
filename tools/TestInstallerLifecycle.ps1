# Exercise the production WiX recipe under a new installation identity.
# All payloads, MSI logs and receipts remain under ignored artifacts/wizard.
[CmdletBinding()]
param([string]$PreviousPayload, [string]$CurrentPayload='artifacts/win-x64')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot/Checksums.ps1"
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$id = [guid]::NewGuid().ToString('N')
$name = "EquityFlow-Check-$id"
$work = Join-Path $root "artifacts\wizard\$id"
$local = [Environment]::GetFolderPath('LocalApplicationData')
$defaultProgram = Join-Path $local "Programs\$name"
$program = Join-Path $work 'Custom location\Installed app'
$data = Join-Path $local $name
$marker = Join-Path $data 'synthetic-account.txt'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
$key = "HKCU:\Software\$name\Installation"
$upgrade = [guid]::NewGuid().ToString().ToUpperInvariant()
$component = [guid]::NewGuid().ToString().ToUpperInvariant()
$installer = New-Object -ComObject WindowsInstaller.Installer
$summary = Join-Path $work 'results.txt'

function Write-LifecycleResult([string]$Message) {
    Add-Content -LiteralPath $summary -Encoding UTF8 -Value $Message
    Write-Output $Message
}

function Get-LifecycleVersion([string]$Value) {
    $parsed = $null
    if (![version]::TryParse($Value, [ref]$parsed) -or $parsed.Build -lt 0 -or $parsed.Revision -ne -1 -or
        $parsed.ToString() -ne $Value -or $parsed.Major -gt 255 -or $parsed.Minor -gt 255 -or $parsed.Build -gt 65535) {
        throw "Expected a three-part MSI version, found '$Value'."
    }
    return $parsed
}

function Get-PayloadVersion([string]$Payload) {
    $exe = (Resolve-Path -LiteralPath (Join-Path $Payload 'EquityFlow.exe')).Path
    $value = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion.Split('+')[0]
    return Get-LifecycleVersion $value
}

function Get-SyntheticBaseline([version]$Target) {
    # Without a previous executable, vary only the MSI version for an installer-only test.
    if ($Target.Build -gt 0) { return [version]::new($Target.Major, $Target.Minor, $Target.Build - 1) }
    if ($Target.Minor -gt 0) { return [version]::new($Target.Major, $Target.Minor - 1, 0) }
    if ($Target.Major -gt 0) { return [version]::new($Target.Major - 1, 0, 0) }
    throw 'There is no lower version for an upgrade test.'
}

function Get-MsiValue($Object, [string]$Name, [object[]]$Values = @()) {
    $Object.GetType().InvokeMember($Name, [Reflection.BindingFlags]::GetProperty, $null, $Object, $Values)
}

function Invoke-MsiMethod($Object, [string]$Name, [object[]]$Values = @()) {
    $Object.GetType().InvokeMember($Name, [Reflection.BindingFlags]::InvokeMethod, $null, $Object, $Values)
}

function Assert-FixtureProperties([string]$File, [string]$Version, [string]$Code) {
    # Check the compiled MSI, not just the test input, before touching Windows Installer.
    $database = Invoke-MsiMethod $installer OpenDatabase @($File, 0)
    try {
        $view = Invoke-MsiMethod $database OpenView @('SELECT `Property`, `Value` FROM `Property`')
        [void](Invoke-MsiMethod $view Execute)
        $properties = @{}
        while ($null -ne ($row = Invoke-MsiMethod $view Fetch)) {
            $properties[(Get-MsiValue $row StringData @(1))] = Get-MsiValue $row StringData @(2)
            [void][Runtime.InteropServices.Marshal]::ReleaseComObject($row)
        }
        [void](Invoke-MsiMethod $view Close)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($view)
        if ($properties.ProductCode -ne $Code -or $properties.UpgradeCode -ne "{$upgrade}" -or
            $properties.ProductName -ne $name -or $properties.ProductVersion -ne $Version) {
            throw "Refusing to run an unexpected MSI from $File."
        }
    } finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($database) }
}

function New-InstallerFixture([string]$Version, [string]$Payload, [string]$ExpectedExeVersion) {
    $dir = Join-Path $work $Version
    [void][IO.Directory]::CreateDirectory($dir)
    $package = Join-Path $dir 'fixture.msi'
    $wxs = Join-Path $dir 'fixture.wxs'
    $guide = Join-Path $dir 'UserGuide.md'
    $product = [guid]::NewGuid().ToString().ToUpperInvariant()
    foreach ($file in 'EquityFlow.exe','THIRD-PARTY-NOTICES.txt') {
        Copy-Item -LiteralPath (Join-Path $Payload $file) -Destination (Join-Path $dir $file)
    }
    $actual = (Get-PayloadVersion $dir).ToString()
    if ($actual -ne $ExpectedExeVersion) { throw "The $Version fixture needs a $ExpectedExeVersion executable, found $actual." }
    Set-Content -LiteralPath $guide -Value "Synthetic installation marker $id $Version" -Encoding UTF8
    [xml]$recipe = Get-Content -LiteralPath (Join-Path $root 'installer\EquityFlow.wxs') -Raw -Encoding UTF8
    $packageNode = $recipe.Wix.Package
    $directory = $recipe.SelectSingleNode("//*[local-name()='Directory' and @Id='INSTALLDIR']")
    $part = $directory.Component
    if ($packageNode.Scope -ne 'perUser' -or $part.RegistryValue.Root -ne 'HKCU' -or
        $part.Guid -eq $component -or $packageNode.UpgradeCode -eq $upgrade -or
        $part.Shortcut.Directory -ne 'ProgramMenuFolder' -or $directory.Name -ne 'EquityFlow') {
        throw 'Unexpected production definition. Review isolation before testing.'
    }
    $packageNode.Name = $name
    # The lifecycle fixture exercises registration and replacement, without recompressing a self-contained runtime twice.
    $packageNode.MediaTemplate.CompressionLevel = 'none'
    $packageNode.UpgradeCode = $upgrade
    $packageNode.SetAttribute('ProductCode', $product)
    $directory.Name = $name
    $part.Guid = $component
    $part.RegistryValue.Key = "Software\$name\Installation"
    $packageNode.SelectSingleNode(".//*[local-name()='RegistrySearch' and @Id='PreviousProgramDirectory']").SetAttribute('Key',"Software\$name\Installation")
    $packageNode.SelectSingleNode(".//*[local-name()='SetProperty' and @Id='EF_DATAROOT']").SetAttribute('Value',"[LocalAppDataFolder]$name\")
    $part.Shortcut.Name = $name
    foreach ($file in $part.File) {
        $leaf = [IO.Path]::GetFileName($file.Source)
        if ($leaf -eq 'UserGuide.md') { $file.SetAttribute('Source', [string]$guide) }
        elseif ($leaf -in 'EquityFlow.exe','THIRD-PARTY-NOTICES.txt') { $file.SetAttribute('Source', [string](Join-Path $dir $leaf)) }
        else { throw "Unknown fixture payload $leaf" }
    }
    $recipe.Save($wxs)
    rtk proxy .tools/wix.exe build $wxs installer/Wizard.wxs installer/Wizard.en-us.wxl -culture en-US -arch x64 -ext $extension -d "Art=$art" -d "EquityFlowVersion=$Version" -intermediateFolder "$dir\obj" -o $package | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Failed to build isolated MSI $Version." }
    [void](Assert-FixtureProperties $package $Version "{$product}")
    return [pscustomobject]@{ File=$package; Code="{$product}"; Guide=$guide; Version=$Version; Folder=$dir; ExeVersion=$actual }
}

function Invoke-InstallerFixture($Fixture,[string]$Step,[switch]$Remove) {
    $log = Join-Path $work "$Step.log"
    if ($Remove) {
        if ($Fixture.Code -notmatch '^\{[0-9A-F-]{36}\}$' -or
            (Get-MsiValue $installer ProductInfo @($Fixture.Code, 'ProductName')) -ne $name) {
            throw 'Refusing to remove an unrelated installation.'
        }
        $action = @('/x', $Fixture.Code)
    } elseif ($Step -eq 'repair') {
        $action = @('/fa', ('"' + $Fixture.File + '"'))
    } else {
        $action = @('/i', ('"' + $Fixture.File + '"'))
    }
    if ($Step -eq 'install') { $action += ('INSTALLDIR="' + $program + '"') }
    $arguments = $action + @('/qn','/norestart','/L*v',('"' + $log + '"'))
    $proc = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList $arguments -PassThru -Wait -WindowStyle Hidden
    if ($proc.ExitCode -ne 0) { throw "Installer $Step returned $($proc.ExitCode). Review $log" }
}

function Confirm-InstallerFixture($Fixture) {
    if ((Get-MsiValue $installer ProductState @($Fixture.Code)) -ne 5 -or
        (Get-MsiValue $installer ProductInfo @($Fixture.Code, 'VersionString')) -ne $Fixture.Version) {
        throw 'Unexpected Windows Installer registration.'
    }
    if ((Get-ItemProperty -LiteralPath $key -Name Directory).Directory.TrimEnd('\') -ne $program) {
        throw "Incorrect per-user location. Inspect the fixture logs."
    }
    if (!(Test-Path -LiteralPath $shortcut)) { throw 'Missing per-user shortcut.' }
    $shell = New-Object -ComObject WScript.Shell
    try {
        if ($shell.CreateShortcut($shortcut).TargetPath -ne (Join-Path $program 'EquityFlow.exe')) {
            throw 'Incorrect shortcut target.'
        }
    } finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell) }
    if (Test-Path -LiteralPath $defaultProgram) { throw 'The installer wrote to the default application folder.' }
    foreach ($source in (Join-Path $Fixture.Folder 'EquityFlow.exe'), (Join-Path $Fixture.Folder 'THIRD-PARTY-NOTICES.txt'), $Fixture.Guide) {
        $target = Join-Path $program ([IO.Path]::GetFileName($source))
        if ((Get-EquityFlowChecksum $source) -ne (Get-EquityFlowChecksum $target)) {
            throw "Payload mismatch at $target."
        }
    }
}

function Confirm-DataMarker {
    if ((Get-Content -LiteralPath $marker -Raw -Encoding UTF8).Trim() -ne $id) { throw 'Synthetic data changed.' }
}

Push-Location $root
$fixtures = @()
try {
    $props = [xml](Get-Content -LiteralPath 'Directory.Build.props' -Raw)
    $target = Get-LifecycleVersion $props.Project.PropertyGroup.Version
    if ((Get-PayloadVersion $CurrentPayload) -ne $target) {
        throw "Publish the current $target executable before testing the installer."
    }
    $baseline = if ($PreviousPayload) { $PreviousPayload } else { $CurrentPayload }
    $baselineExe = Get-PayloadVersion $baseline
    $previous = if ($PreviousPayload) { $baselineExe } else { Get-SyntheticBaseline $target }
    if ($previous -ge $target) { throw "Previous payload $previous must be older than $target." }
    foreach ($path in $program,$defaultProgram,$data,$shortcut,$key,$work) {
        if (Test-Path -LiteralPath $path) { throw "Test location already exists: $path" }
    }
    [void][IO.Directory]::CreateDirectory($work)
    Write-LifecycleResult "Isolated per-user installation $id on $([Environment]::OSVersion.VersionString)"
    . "$PSScriptRoot/../installer/WizardAssets.ps1"
    $art = Join-Path $work 'art'
    New-EquityFlowWizardAssets $art
    $extension = Get-EquityFlowUiExtension
    $old = New-InstallerFixture $previous $baseline $baselineExe
    $next = New-InstallerFixture $target $CurrentPayload $target
    Write-LifecycleResult "Executable versions $($old.ExeVersion) to $($next.ExeVersion)"
    if ($old.Code -eq $next.Code) { throw 'A major upgrade requires different product IDs.' }
    foreach ($fixture in $next,$old) {
        if ((Get-MsiValue $installer ProductState @($fixture.Code)) -ne -1) { throw 'Fixture ID collision.' }
    }
    $fixtures = @($next,$old)
    Invoke-InstallerFixture $old 'install'
    Confirm-InstallerFixture $old
    Write-LifecycleResult "PASS install $previous to a custom path, registration, shortcut and all file hashes"
    [void][IO.Directory]::CreateDirectory($data)
    Set-Content -LiteralPath $marker -Value $id -Encoding UTF8
    Invoke-InstallerFixture $next 'upgrade'
    Confirm-InstallerFixture $next
    if ((Get-MsiValue $installer ProductState @($old.Code)) -ne -1) { throw 'Previous installation is still registered.' }
    Confirm-DataMarker
    Write-LifecycleResult "PASS unattended upgrade $target without INSTALLDIR, custom path and synthetic data preserved"
    $guide = Join-Path $program 'UserGuide.md'
    if ((Get-EquityFlowChecksum $guide) -ne (Get-EquityFlowChecksum $next.Guide)) { throw 'Unexpected fixture guide.' }
    Remove-Item -LiteralPath $guide
    Invoke-InstallerFixture $next 'repair'
    Confirm-InstallerFixture $next
    Confirm-DataMarker
    Write-LifecycleResult 'PASS repair, missing fixture guide restored in custom folder and synthetic data preserved'
    Invoke-InstallerFixture $next 'uninstall' -Remove
    if ((Get-MsiValue $installer ProductState @($next.Code)) -ne -1 -or
        (Test-Path -LiteralPath $shortcut) -or (Test-Path -LiteralPath $key) -or (Test-Path -LiteralPath $program)) {
        throw 'Uninstall left fixture registration, shortcut or program files.'
    }
    Confirm-DataMarker
    Write-LifecycleResult 'PASS uninstall, shortcut and application removed, synthetic data preserved'
    Write-Output "Lifecycle receipts: $work"
} finally {
    foreach ($fixture in $fixtures) {
        if ((Get-MsiValue $installer ProductState @($fixture.Code)) -eq 5) {
            Invoke-InstallerFixture $fixture "cleanup-$($fixture.Version)" -Remove
        }
    }
    # Never recurse through AppData. Only remove the known test marker and its empty folder.
    if ((Test-Path -LiteralPath $marker) -and (Get-Content -LiteralPath $marker -Raw -Encoding UTF8).Trim() -eq $id) {
        Remove-Item -LiteralPath $marker
        if (!(Get-ChildItem -LiteralPath $data -Force)) { [IO.Directory]::Delete($data, $false) }
    }
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($installer)
    Pop-Location
}
