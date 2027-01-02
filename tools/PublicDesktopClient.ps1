# Only use a dedicated installed-app client approved for public distribution.
# Never pass a client ID, secret, authorization grant or user data on the command line.
function New-EquityFlowPublicClientResource([string]$JsonPath) {
    $inputFile=Get-Item -LiteralPath $JsonPath -ErrorAction Stop
    $root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\')+'\'
    if($inputFile.PSIsContainer -or $inputFile.FullName.StartsWith($root,[StringComparison]::OrdinalIgnoreCase) -or
        $inputFile.Name -ne 'EquityFlow-Public-Windows.json' -or $inputFile.Length -gt 65536){
        throw 'Use a dedicated EquityFlow-Public-Windows.json outside the repository.'
    }
    try {
        $document=[IO.File]::ReadAllText($inputFile.FullName) | ConvertFrom-Json -ErrorAction Stop
        $app=$document.installed
        $valid=$null -ne $app -and $null -eq $document.web -and $null -eq $document.type -and
            $app.client_id -is [string] -and $app.client_id -cmatch '^[0-9]+-[a-zA-Z0-9_-]+\.apps\.googleusercontent\.com\z' -and
            $app.client_secret -is [string] -and $app.client_secret -cmatch '^[a-zA-Z0-9_-]{8,200}\z' -and
            $app.auth_uri -ceq 'https://accounts.google.com/o/oauth2/auth' -and
            $app.token_uri -ceq 'https://oauth2.googleapis.com/token' -and
            $app.redirect_uris -contains 'http://localhost'
    } catch { throw 'Could not read the public desktop OAuth configuration.' }
    if(!$valid){throw 'Expected a Google installed desktop application with a localhost redirect.'}
    # Only these two public protocol values go into the release. The downloaded JSON
    # and any unrelated fields are never passed to MSBuild or copied into the app.
    $path=Join-Path ([IO.Path]::GetTempPath()) ('equityflow-'+[Guid]::NewGuid().ToString('N')+'.oauth')
    $stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
        $payload=[Text.Encoding]::UTF8.GetBytes($app.client_id+"`n"+$app.client_secret)
        $stream.Write($payload,0,$payload.Length)
    } finally { $stream.Dispose() }
    return $path
}
