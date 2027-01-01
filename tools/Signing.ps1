# Explicit opt-in. Do not pick a certificate automatically or store a private key here.
function Find-EquityFlowSignTool([string]$Path) {
    if (!$Path) {
        $sdk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
        $tool = Get-ChildItem -Path "$sdk\*\x64\signtool.exe" -File -ErrorAction SilentlyContinue |
            Sort-Object -Property LastWriteTime -Descending | Select-Object -First 1
        if ($tool) { $Path = $tool.FullName }
    }
    if (!$Path -or [IO.Path]::GetFileName($Path) -ne 'signtool.exe' -or !(Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw 'Install the Microsoft Windows SDK signing tools or specify -SignToolPath for a trusted signtool.exe.'
    }
    return (Resolve-Path -LiteralPath $Path).Path
}

function Confirm-EquityFlowSigner([string]$Thumbprint, [uri]$TimestampServer) {
    if ($Thumbprint -notmatch '^[a-fA-F0-9]{40}$') { throw 'Specify the 40 hex digits of the approved certificate thumbprint.' }
    if (!$TimestampServer -or !$TimestampServer.IsAbsoluteUri -or $TimestampServer.Scheme -ne 'https' -or
        $TimestampServer.UserInfo -or $TimestampServer.Query -or $TimestampServer.Fragment) {
        throw 'Specify an absolute HTTPS RFC 3161 timestamp service without credentials or query parameters.'
    }
    $store = [Security.Cryptography.X509Certificates.X509Store]::new('My','CurrentUser')
    try {
        $store.Open([Security.Cryptography.X509Certificates.OpenFlags]::ReadOnly)
        $matchesById = $store.Certificates.Find('FindByThumbprint',$Thumbprint,$false)
        if ($matchesById.Count -ne 1) { throw 'The selected certificate is unavailable in CurrentUser\My.' }
        $cert = $matchesById[0]
        if (!$cert.HasPrivateKey -or $cert.NotAfter -le [DateTime]::Now -or $cert.NotBefore -gt [DateTime]::Now) {
            throw 'The specified certificate must be valid now and have a signing key.'
        }
        if ($cert.Issuer -eq $cert.Subject) { throw 'A self-issued certificate cannot be used for this release.' }
        $allowsSigning = $false
        foreach ($extension in $cert.Extensions) {
            if ($extension.Oid.Value -eq '2.5.29.37' -and
                $extension.EnhancedKeyUsages.Value -contains '1.3.6.1.5.5.7.3.3') { $allowsSigning = $true }
        }
        if (!$allowsSigning) { throw 'The specified certificate does not include the code signing purpose.' }
    } finally { $store.Dispose() }
}

function Confirm-EquityFlowSignature([string]$Tool,[string]$File) {
    rtk proxy $Tool verify /pa /all /tw $File
    if ($LASTEXITCODE -ne 0) { throw "Signature or timestamp verification failed for $File." }
}

function Set-EquityFlowSignature([string]$Tool,[string]$Thumbprint,[uri]$TimestampServer,[string]$File) {
    rtk proxy $Tool sign /s My /sha1 $Thumbprint /fd SHA256 /tr $TimestampServer.AbsoluteUri /td SHA256 $File
    if ($LASTEXITCODE -ne 0) { throw "Signing failed for $File." }
    Confirm-EquityFlowSignature $Tool $File
}
