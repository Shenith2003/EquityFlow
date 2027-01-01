function Get-EquityFlowChecksum([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead((Resolve-Path -LiteralPath $Path).Path)
    try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
    finally { $stream.Dispose(); $sha.Dispose() }
}

function Write-EquityFlowChecksums {
    $files = 'artifacts/win-x64/EquityFlow.exe','artifacts/EquityFlow-Setup-x64.msi'
    $files | ForEach-Object { "$(Get-EquityFlowChecksum $_)  $([IO.Path]::GetFileName($_))" } |
        Set-Content -LiteralPath artifacts/SHA256SUMS.txt -Encoding Ascii
}
