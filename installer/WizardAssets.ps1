# Recreate the MSI's decorative artwork from the app icon every time.
# MSI renders the text, path editor, buttons and accessible names separately.
function New-EquityFlowWizardAssets([string]$Destination) {
    [void][IO.Directory]::CreateDirectory($Destination)
    Add-Type -AssemblyName System.Drawing
    $iconFile = (Resolve-Path -LiteralPath 'src/Desktop/Assets/EquityFlow.ico').Path
    # The multi-resolution application icon contains PNG frames (tools/Icon.ps1).
    $icon = [IO.File]::ReadAllBytes($iconFile)
    $largest = 6 + 16 * ([BitConverter]::ToUInt16($icon,4)-1)
    $image = [IO.MemoryStream]::new($icon,[BitConverter]::ToInt32($icon,$largest+12),[BitConverter]::ToInt32($icon,$largest+8),$false)
    $logo = [Drawing.Image]::FromStream($image)

    function Get-BrandColor([string]$Color) { [Drawing.ColorTranslator]::FromHtml($Color) }
    function Draw-BrandRect($G, $Color, $X, $Y, $W, $H) {
        $brush = [Drawing.SolidBrush]::new((Get-BrandColor $Color))
        try { $G.FillRectangle($brush, [int]$X, [int]$Y, [int]$W, [int]$H) } finally { $brush.Dispose() }
    }
    function Draw-BrandCurve($G, $Color, $Size, $Pairs) {
        $points = [Drawing.PointF[]]@(
            foreach ($pair in $Pairs.Split(' ')) {
                $xy = $pair.Split(',')
                [Drawing.PointF]::new([single]$xy[0], [single]$xy[1])
            }
        )
        $pen = [Drawing.Pen]::new((Get-BrandColor $Color), [single]$Size)
        $pen.LineJoin = 'Round'
        $pen.StartCap = 'Round'
        $pen.EndCap = 'Round'
        try { $G.DrawLines($pen, $points) } finally { $pen.Dispose() }
    }
    function Draw-BrandShape($G, $Color, $Pairs) {
        $points = [Drawing.PointF[]]@(
            foreach ($pair in $Pairs.Split(' ')) {
                $xy = $pair.Split(',')
                [Drawing.PointF]::new([single]$xy[0], [single]$xy[1])
            }
        )
        $brush = [Drawing.SolidBrush]::new((Get-BrandColor $Color))
        try { $G.FillPolygon($brush, $points) } finally { $brush.Dispose() }
    }
    try {
        foreach ($size in 'dialog','banner') {
            $height = if ($size -eq 'dialog') { 624 } else { 118 }
            $bitmap = [Drawing.Bitmap]::new(986,$height,[Drawing.Imaging.PixelFormat]::Format24bppRgb)
            $g = [Drawing.Graphics]::FromImage($bitmap)
            try {
                $g.SmoothingMode = 'AntiAlias'
                $g.InterpolationMode = 'HighQualityBicubic'
                $g.Clear([Drawing.Color]::White)
                if ($size -eq 'dialog') {
                    Draw-BrandRect $g '#0F172A' 0 0 304 624
                    $g.SetClip([Drawing.Rectangle]::new(0,0,304,624))
                    for ($y=271; $y -lt 620; $y+=54) { Draw-BrandRect $g '#1C2D49' 0 $y 305 2 }
                    for ($x=17; $x -lt 310; $x+=54) { Draw-BrandRect $g '#1C2D49' $x 264 2 360 }
                    Draw-BrandShape $g '#122A54' '-10,483 36,436 86,458 157,369 198,398 278,275 314,309 314,638 -10,638'
                    Draw-BrandShape $g '#193F94' '-10,520 89,486 123,504 228,397 259,429 314,390 314,638 -10,638'
                    Draw-BrandShape $g '#2563EB' '-8,594 34,553 77,575 139,508 198,525 302,422 314,425 314,638 -8,638'
                    Draw-BrandCurve $g '#38BDF8' 6 '-10,483 36,436 86,458 157,369 198,398 278,275 314,309'
                    Draw-BrandCurve $g '#93C5FD' 4 '-8,594 34,553 77,575 139,508 198,525 305,419'
                    $dot = [Drawing.SolidBrush]::new((Get-BrandColor '#E0F2FE'))
                    try { $g.FillEllipse($dot,150,362,14,14); $g.FillEllipse($dot,271,268,14,14) } finally { $dot.Dispose() }
                    $g.DrawImage($logo,[Drawing.Rectangle]::new(86,82,132,132))
                } else {
                    Draw-BrandRect $g '#EFF6FF' 0 0 986 118
                    Draw-BrandShape $g '#DBEAFE' '684,118 796,26 840,61 938,-9 991,0 991,119'
                    Draw-BrandShape $g '#BFDBFE' '764,119 842,75 884,88 986,15 988,121'
                    Draw-BrandRect $g '#2563EB' 0 0 9 118
                    $g.DrawImage($logo,[Drawing.Rectangle]::new(876,19,80,80))
                }
                $bitmap.Save((Join-Path $Destination "$size.bmp"), [Drawing.Imaging.ImageFormat]::Bmp)
            } finally { $g.Dispose(); $bitmap.Dispose() }
        }
    } finally { $logo.Dispose(); $image.Dispose() }
}

function Get-EquityFlowUiExtension {
    $ext = Join-Path $PWD '.tools\.wix\extensions\WixToolset.UI.wixext\5.0.2\wixext5\WixToolset.UI.wixext.dll'
    if (!(Test-Path -LiteralPath $ext -PathType Leaf)) {
        Push-Location .tools
        try {
            rtk proxy .\wix.exe extension add WixToolset.UI.wixext/5.0.2 | Out-Host
            if ($LASTEXITCODE -ne 0) { throw 'WiX UI restoration failed.' }
        } finally { Pop-Location }
    }
    return (Resolve-Path -LiteralPath $ext).Path
}
