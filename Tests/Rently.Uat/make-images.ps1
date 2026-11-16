param([string]$OutDir)
# Generates labelled demo JPEGs for the Rently UAT (listing photos, banners, sample ID documents, claim evidence, avatars).
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$jpeg = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
$ep = New-Object System.Drawing.Imaging.EncoderParameters 1
$ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 82L

function New-Img([string]$file, [int]$w, [int]$h, [string]$c1, [string]$c2, [string]$title, [string]$sub, [string]$tag) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $rect = New-Object System.Drawing.Rectangle 0, 0, $w, $h
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.ColorTranslator]::FromHtml($c1)), ([System.Drawing.ColorTranslator]::FromHtml($c2)), 35
    $g.FillRectangle($br, $rect)
    $soft = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(40, 255, 255, 255))
    $g.FillEllipse($soft, [int]($w * 0.55), [int](-$h * 0.2), [int]($w * 0.7), [int]($h * 0.9))
    $g.FillEllipse($soft, [int](-$w * 0.15), [int]($h * 0.55), [int]($w * 0.5), [int]($h * 0.6))
    $white = [System.Drawing.Brushes]::White
    $f1 = New-Object System.Drawing.Font 'Segoe UI Semibold', ([single]([Math]::Max(18, $w / 22))), ([System.Drawing.FontStyle]::Bold)
    $f2 = New-Object System.Drawing.Font 'Segoe UI', ([single]([Math]::Max(12, $w / 45)))
    $f3 = New-Object System.Drawing.Font 'Segoe UI', ([single]([Math]::Max(10, $w / 70))), ([System.Drawing.FontStyle]::Bold)
    $layout = New-Object System.Drawing.RectangleF ([single]($w * 0.07)), ([single]($h * 0.52)), ([single]($w * 0.86)), ([single]($h * 0.3))
    $g.DrawString($title, $f1, $white, $layout)
    if ($sub) { $g.DrawString($sub, $f2, $white, [single]($w * 0.07), [single]($h * 0.8)) }
    if ($tag) { $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(90, 0, 0, 0))), [single]($w * 0.07), [single]($h * 0.1), [single]($g.MeasureString($tag, $f3).Width + 24), [single]($f3.Height + 12)); $g.DrawString($tag, $f3, $white, [single]($w * 0.07 + 12), [single]($h * 0.1 + 6)) }
    $bmp.Save((Join-Path $OutDir $file), $jpeg, $ep)
    $g.Dispose(); $bmp.Dispose()
}

$palette = @{ cameras = @('#0B4A40', '#1E8A70'); tools = @('#7A3E0B', '#D9822B'); events = @('#3B1F6B', '#8E5BD6'); party = @('#8A1C4A', '#E0577F'); outdoor = @('#2F4A12', '#7FA83A');
              electronics = @('#12355B', '#3F7CC4'); sports = @('#0D5C63', '#33B5A5'); music = @('#4A2C0F', '#B57A3A'); furniture = @('#5B4636', '#A88B6B'); vehicles = @('#222A33', '#5C6B7A');
              office = @('#2D3A4A', '#7389A3'); fashion = @('#6B1F3A', '#C46A8C'); other = @('#3D3D3D', '#8A8A8A') }
$items = Import-Csv -Path (Join-Path $PSScriptRoot 'items.csv')
foreach ($i in $items) {
    $c = $palette[$i.Cat]
    New-Img "$($i.Key)-1.jpg" 1200 800 $c[0] $c[1] $i.Name $i.Sub ('RENTLY DEMO PHOTO')
    New-Img "$($i.Key)-2.jpg" 1200 800 $c[1] $c[0] $i.Name 'Detail view' ('RENTLY DEMO PHOTO')
}
New-Img 'banner-1.jpg' 1600 600 '#0B4A40' '#13A37F' 'Rent it. Use it. Return it.' 'Cameras, tools, camping kits and party gear across the UAE' 'NEW THIS SEASON'
New-Img 'banner-2.jpg' 1600 600 '#7A3E0B' '#E0A040' 'Desert camping season is here' 'Tents, coolers and 4x4 recovery kits from verified members' 'WINTER 2026'
New-Img 'banner-3.jpg' 1600 600 '#3B1F6B' '#B27BFF' 'Planning an event?' 'Sound systems, lighting and furniture delivered in Dubai' 'EVENTS'
foreach ($p in 'customer', 'member', 'sara', 'omar', 'priya', 'aisha', 'khalid', 'fatima', 'rahul', 'noura', 'james') {
    New-Img "id-$p-front.jpg" 1000 630 '#5B6770' '#9AA6AE' 'SAMPLE - NOT A REAL ID' "Demo identity document for $p@rently.test" 'UAT TEST DOCUMENT'
}
New-Img 'evidence-scratch.jpg' 1200 800 '#4A3A2A' '#9C8466' 'Scratch on lens barrel' 'Photo taken at return inspection' 'CLAIM EVIDENCE'
New-Img 'evidence-missing.jpg' 1200 800 '#3A3A4A' '#7C7C9C' 'Missing battery charger' 'Accessory checklist at return' 'CLAIM EVIDENCE'
New-Img 'evidence-condition.jpg' 1200 800 '#2A4A3A' '#669C84' 'Condition at pickup' 'Recorded by owner' 'CONDITION REPORT'
New-Img 'avatar-staff.jpg' 600 600 '#0B4A40' '#1E8A70' 'RS' 'Rently staff' ''
Get-ChildItem $OutDir -Filter *.jpg | Measure-Object | ForEach-Object { "images: $($_.Count)" }
