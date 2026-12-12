param(
    [string]$OutputPath = ''
)

$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $PSScriptRoot
$runtimeRoot = Join-Path $projectRoot 'scrcpy-win64-v3.3.4'
$output = if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    Join-Path $projectRoot 'AndroidRemote.exe'
} else {
    $OutputPath
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$manifest = Join-Path $PSScriptRoot 'app.manifest'

if (-not (Test-Path $compiler)) {
    throw "C# compiler not found: $compiler"
}

$runtimeFiles = @(
    'adb.exe',
    'AdbWinApi.dll',
    'AdbWinUsbApi.dll',
    'avcodec-61.dll',
    'avformat-61.dll',
    'avutil-59.dll',
    'libusb-1.0.dll',
    'scrcpy.exe',
    'scrcpy-server',
    'SDL2.dll',
    'swresample-5.dll'
)

foreach ($name in $runtimeFiles) {
    $path = Join-Path $runtimeRoot $name
    if (-not (Test-Path $path)) {
        throw "Missing scrcpy runtime file: $path"
    }
}

$tempRoot = Join-Path $env:TEMP ('AndroidRemote-build-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null

try {
    $sha256 = [System.Security.Cryptography.SHA256]::Create()
    $hashText = [System.Text.StringBuilder]::new()
    foreach ($name in $runtimeFiles) {
        $bytes = [System.IO.File]::ReadAllBytes((Join-Path $runtimeRoot $name))
        $hash = $sha256.ComputeHash($bytes)
        [void]$hashText.Append($name).Append(':')
        foreach ($item in $hash) {
            [void]$hashText.Append($item.ToString('x2'))
        }
        [void]$hashText.AppendLine()
    }
    $buildId = [BitConverter]::ToString($sha256.ComputeHash(
        [System.Text.Encoding]::UTF8.GetBytes($hashText.ToString()))).Replace('-', '').Substring(0, 16).ToLowerInvariant()
    $sha256.Dispose()
    $runtimeIdFile = Join-Path $tempRoot 'runtime-id.txt'
    [System.IO.File]::WriteAllText($runtimeIdFile, $buildId, [System.Text.Encoding]::UTF8)

    Add-Type -AssemblyName System.Drawing
    $sourceIcon = Join-Path $PSScriptRoot 'app-logo-transparent.png'
    $source = [System.Drawing.Image]::FromFile($sourceIcon)
    $sizes = @(16, 24, 32, 48, 64, 128, 256)
    $payloads = New-Object 'byte[][]' $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $size = $sizes[$i]
        $bitmap = New-Object System.Drawing.Bitmap $size, $size
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
        $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $graphics.DrawImage($source, 0, 0, $size, $size)
        $graphics.Dispose()

        # 透明像素中的隐藏白色会在缩放时扩散到边缘，保留为可见白边。
        for ($y = 0; $y -lt $size; $y++) {
            for ($x = 0; $x -lt $size; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.A -lt 255) {
                    $bitmap.SetPixel($x, $y, [System.Drawing.Color]::Transparent)
                }
            }
        }

        $stream = New-Object System.IO.MemoryStream
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $payloads[$i] = $stream.ToArray()
        $stream.Dispose()
        $bitmap.Dispose()
    }
    $source.Dispose()

    $iconFile = Join-Path $tempRoot 'app.ico'
    $iconStream = [System.IO.File]::Create($iconFile)
    $writer = New-Object System.IO.BinaryWriter($iconStream)
    $writer.Write([System.UInt16]0)
    $writer.Write([System.UInt16]1)
    $writer.Write([System.UInt16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $size = $sizes[$i]
        $dimension = if ($size -eq 256) { 0 } else { $size }
        $writer.Write([System.Byte]$dimension)
        $writer.Write([System.Byte]$dimension)
        $writer.Write([System.Byte]0)
        $writer.Write([System.Byte]0)
        $writer.Write([System.UInt16]1)
        $writer.Write([System.UInt16]32)
        $writer.Write([System.Int32]$payloads[$i].Length)
        $writer.Write([System.Int32]$offset)
        $offset += $payloads[$i].Length
    }
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $writer.Write($payloads[$i])
    }
    $writer.Flush()
    $writer.Dispose()
    $iconStream.Dispose()

    $sources = @(
        (Join-Path $PSScriptRoot 'AndroidRemote.cs'),
        (Join-Path $PSScriptRoot 'MainForm.cs'),
        (Join-Path $PSScriptRoot 'MainForm.Pages.cs'),
        (Join-Path $PSScriptRoot 'MainForm.Logic.cs')
    )

    $arguments = @(
        '/nologo',
        '/target:winexe',
        '/platform:anycpu',
        '/optimize+',
        '/langversion:5',
        '/codepage:65001',
        '/main:AndroidRemote.Program',
        "/out:$output",
        "/win32manifest:$manifest",
        "/win32icon:$iconFile",
        "/resource:$iconFile,AndroidRemote.Resources.app.ico",
        '/reference:System.dll',
        '/reference:System.Core.dll',
        '/reference:System.Drawing.dll',
        '/reference:System.Windows.Forms.dll',
        "/resource:$runtimeIdFile,AndroidRemote.Resources.runtime-id.txt",
        "/resource:$sourceIcon,AndroidRemote.Resources.icon.png"
    )
    foreach ($name in $runtimeFiles) {
        $arguments += "/resource:$(Join-Path $runtimeRoot $name),AndroidRemote.Resources.$name"
    }
    foreach ($name in @('wxpay.png', 'alipay.png')) {
        $qrPath = Join-Path $PSScriptRoot $name
        if (Test-Path $qrPath) {
            $arguments += "/resource:$qrPath,AndroidRemote.Resources.$name"
        }
    }
    $arguments += $sources

    & $compiler @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Compilation failed. Exit code: $LASTEXITCODE"
    }

    $file = Get-Item $output
    Write-Host "Build complete: $($file.FullName)"
    Write-Host ("File size: {0:N2} MB" -f ($file.Length / 1MB))
    Write-Host 'scrcpy 3.3.4, ADB and all runtime dependencies are embedded.'
}
finally {
    if (Test-Path $tempRoot) {
        [GC]::Collect()
        [GC]::WaitForPendingFinalizers()
        Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
