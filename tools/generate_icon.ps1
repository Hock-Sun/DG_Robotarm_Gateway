Add-Type -AssemblyName System.Drawing

$outputPath = "E:\code\GD_YGADSJ\armgateway\ArmGateway\app.ico"
$sizes = @(16, 32, 48, 64, 128)

function Draw-ArmGatewayIcon([int]$size) {
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = $size * 0.05
    $radius = $size * 0.20
    $rect = [System.Drawing.RectangleF]::new($pad, $pad, $size - 2 * $pad, $size - 2 * $pad)
    $d = $radius * 2

    # 圆角底板
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc([float]$rect.X, [float]$rect.Y, [float]$d, [float]$d, 180, 90)
    $path.AddArc([float]($rect.Right - $d), [float]$rect.Y, [float]$d, [float]$d, 270, 90)
    $path.AddArc([float]($rect.Right - $d), [float]($rect.Bottom - $d), [float]$d, [float]$d, 0, 90)
    $path.AddArc([float]$rect.X, [float]($rect.Bottom - $d), [float]$d, [float]$d, 90, 90)
    $path.CloseFigure()

    # 高科技深蓝渐变底
    $topColor = [System.Drawing.Color]::FromArgb(255, 13, 27, 42)
    $botColor = [System.Drawing.Color]::FromArgb(255, 27, 38, 59)
    $brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new($rect, $topColor, $botColor, [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $g.FillPath($brush, $path)

    # 边框
    $edgePen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(180, 65, 90, 119), [Math]::Max(1.0, $size * 0.02))
    $g.DrawPath($edgePen, $path)

    # 基座
    $baseBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 119, 141, 169))
    $baseRect = [System.Drawing.RectangleF]::new($size * 0.28, $size * 0.74, $size * 0.44, $size * 0.12)
    $g.FillRectangle($baseBrush, $baseRect)

    # 关节1 (底座中心)
    $j1 = [System.Drawing.PointF]::new($size * 0.40, $size * 0.70)
    # 关节2 (肘部)
    $j2 = [System.Drawing.PointF]::new($size * 0.32, $size * 0.44)
    # 关节3 (腕部)
    $j3 = [System.Drawing.PointF]::new($size * 0.65, $size * 0.30)
    # 末端挂屏
    $endP = [System.Drawing.PointF]::new($size * 0.74, $size * 0.40)

    $armWidth = [Math]::Max(1.5, $size * 0.08)
    $armPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(255, 88, 166, 255), [float]$armWidth)
    $armPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $armPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    # 连线 (机械臂下段 & 上段)
    $g.DrawLine($armPen, $j1, $j2)
    $g.DrawLine($armPen, $j2, $j3)

    # 末端连接
    $toolPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(255, 167, 139, 250), [Math]::Max(1.2, $size * 0.05))
    $g.DrawLine($toolPen, $j3, $endP)

    # 末端挂屏 (小矩形屏幕)
    $scrW = $size * 0.22
    $scrH = $size * 0.14
    $scrRect = [System.Drawing.RectangleF]::new($endP.X - $scrW * 0.3, $endP.Y - $scrH * 0.2, $scrW, $scrH)
    $scrBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(240, 56, 189, 248))
    $g.FillRectangle($scrBrush, $scrRect)

    # 关节发光圆点
    $jointR = [Math]::Max(1.5, $size * 0.06)
    $jointBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
    $glowPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(200, 31, 111, 235), [Math]::Max(1.0, $size * 0.025))

    foreach ($p in @($j1, $j2, $j3)) {
        $g.FillEllipse($jointBrush, $p.X - $jointR, $p.Y - $jointR, $jointR * 2, $jointR * 2)
        $g.DrawEllipse($glowPen, $p.X - $jointR, $p.Y - $jointR, $jointR * 2, $jointR * 2)
    }

    $g.Dispose()
    return $bmp
}

$imagesData = @()

foreach ($sz in $sizes) {
    $bmp = Draw-ArmGatewayIcon $sz

    # 提取 32 位 DIB 数据（从底部行向上扫描）
    $imgBytesList = [System.Collections.Generic.List[byte]]::new()
    
    # 1. BITMAPINFOHEADER (40 字节)
    $bwHead = [System.IO.BinaryWriter]::new([System.IO.MemoryStream]::new())
    $bwHead.Write([uint32]40)              # biSize
    $bwHead.Write([int32]$sz)              # biWidth
    $bwHead.Write([int32]($sz * 2))        # biHeight (XOR + AND mask)
    $bwHead.Write([uint16]1)              # biPlanes
    $bwHead.Write([uint16]32)             # biBitCount
    $bwHead.Write([uint32]0)              # biCompression = BI_RGB
    $bwHead.Write([uint32]($sz * $sz * 4)) # biSizeImage
    $bwHead.Write([int32]0)               # biXPelsPerMeter
    $bwHead.Write([int32]0)               # biYPelsPerMeter
    $bwHead.Write([uint32]0)              # biClrUsed
    $bwHead.Write([uint32]0)              # biClrImportant
    $headBytes = $bwHead.BaseStream.ToArray()
    $imgBytesList.AddRange($headBytes)

    # 2. XOR Mask: 32 位 ARGB 像素从下往上
    for ($y = $sz - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $sz; $x++) {
            $col = $bmp.GetPixel($x, $y)
            $imgBytesList.Add($col.B)
            $imgBytesList.Add($col.G)
            $imgBytesList.Add($col.R)
            $imgBytesList.Add($col.A)
        }
    }

    # 3. AND Mask: 1 位/像素，每行补齐到 4 字节（32 位透明图标全 0 即可）
    $maskRowBytes = [int][Math]::Ceiling($sz / 32.0) * 4
    $andMask = [byte[]]::new($maskRowBytes * $sz)
    $imgBytesList.AddRange($andMask)

    $bmp.Dispose()

    $fullImageData = $imgBytesList.ToArray()
    $imagesData += [PSCustomObject]@{
        Size = $sz
        Bytes = $fullImageData
    }
}

# 组装 ICO 文件
$ms = [System.IO.MemoryStream]::new()
$bw = [System.IO.BinaryWriter]::new($ms)

# ICO 头部
$bw.Write([uint16]0)      # 保留
$bw.Write([uint16]1)      # 类型 1 = ICO
$bw.Write([uint16]$imagesData.Count) # 数量

$offset = 6 + 16 * $imagesData.Count

foreach ($img in $imagesData) {
    $w = if ($img.Size -ge 256) { 0 } else { [byte]$img.Size }
    $h = if ($img.Size -ge 256) { 0 } else { [byte]$img.Size }

    $bw.Write($w)                         # 宽
    $bw.Write($h)                         # 高
    $bw.Write([byte]0)                    # 颜色数 (0 = 256 或真彩)
    $bw.Write([byte]0)                    # 保留
    $bw.Write([uint16]1)                  # 平面数
    $bw.Write([uint16]32)                 # 位深
    $bw.Write([uint32]$img.Bytes.Length)  # 大小
    $bw.Write([uint32]$offset)            # 偏移
    $offset += $img.Bytes.Length
}

foreach ($img in $imagesData) {
    $bw.Write($img.Bytes)
}

$bw.Flush()
[System.IO.File]::WriteAllBytes($outputPath, $ms.ToArray())
$bw.Dispose()
$ms.Dispose()

Write-Host "✅ 标准 DIB 格式 Windows ICO 生成成功: $outputPath"
