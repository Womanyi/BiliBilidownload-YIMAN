# 涟音 BiliDown 构建脚本（v1.3.0 精简版）
# 用法：powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
# 可选参数：-SkipPublish -SkipInstaller -SkipPortable
param(
    [switch]$SkipPublish,
    [switch]$SkipInstaller,
    [switch]$SkipPortable
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
$sdk = if ($env:LIANYIN_SDK_DIR) { $env:LIANYIN_SDK_DIR } else { 'D:\我的资料\deepseekWork\运行库和sdk' }
$version = '1.3.0'
$dist = Join-Path $root 'dist'
$build = Join-Path $root 'build'
$publish = Join-Path $build 'publish'
$stage = Join-Path $build 'installer-stage'
$portableRoot = Join-Path $build 'portable'
$portableDir = Join-Path $portableRoot "LianyinBiliDown-$version-win-x64"
$ffmpegSrc = Join-Path $sdk 'ffmpeg-win64-static'
$iscc = Join-Path $sdk 'innosetup-6.4.3\app\ISCC.exe'
$sevenZip = Join-Path $sdk '7zip-full\7z.exe'
$dotnet = (Get-Command dotnet -ErrorAction Stop).Source

function Write-Step([string]$text) {
    Write-Host ''
    Write-Host ("== " + $text + " ==") -ForegroundColor Cyan
}

function Assert-Path([string]$path, [string]$label) {
    if (-not (Test-Path -LiteralPath $path)) { throw "缺少$label：$path" }
}

Write-Step '环境检查'
Assert-Path $root '工程目录'
Assert-Path $ffmpegSrc 'FFmpeg 运行库目录'
Assert-Path $iscc 'Inno Setup 编译器'
Assert-Path $sevenZip '7-Zip'
Assert-Path (Join-Path $ffmpegSrc 'bin\ffmpeg.exe') 'ffmpeg.exe'
Assert-Path (Join-Path $root 'resources\app.ico') '应用图标'
Assert-Path (Join-Path $root 'installer\ChineseSimplified.isl') '中文安装界面语言文件'
Write-Host "工作区：$root"
Write-Host "共享 SDK：$sdk"
Write-Host "版本：$version（精简版，不内置固定版 WebView2）"

# ---------------------------------------------------------------- 发布
if (-not $SkipPublish) {
    Write-Step 'dotnet publish（win-x64 自包含）'
    if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }
    & $dotnet publish (Join-Path $root 'src\LianyinBiliDown\LianyinBiliDown.csproj') `
        -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=false -p:DebugType=none -p:DebugSymbols=false `
        -p:SatelliteResourceLanguages=zh-Hans `
        -o $publish -v minimal
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish 失败' }
}
Assert-Path (Join-Path $publish 'LianyinBiliDown.exe') '发布输出 LianyinBiliDown.exe'

# ---------------------------------------------------------------- 安装包运行目录
Write-Step '整理安装包运行目录并裁剪未使用组件'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
robocopy $publish $stage /E /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw '复制发布文件失败' }

# 本软件为 WinForms；不带 WPF。以下文件来自 WindowsDesktop 共享运行时，未被引用，可安全裁剪。
$prune = @(
    'PresentationCore.dll',
    'PresentationFramework.dll',
    'PresentationFramework.Aero.dll',
    'PresentationFramework.Aero2.dll',
    'PresentationFramework.AeroLite.dll',
    'PresentationFramework.Classic.dll',
    'PresentationFramework.Luna.dll',
    'PresentationFramework.Royale.dll',
    'PresentationFramework-SystemCore.dll',
    'PresentationFramework-SystemData.dll',
    'PresentationFramework-SystemDrawing.dll',
    'PresentationFramework-SystemXml.dll',
    'PresentationFramework-SystemXmlLinq.dll',
    'PresentationNative_cor3.dll',
    'PresentationUI.dll',
    'ReachFramework.dll',
    'System.Printing.dll',
    'System.Windows.Controls.Ribbon.dll',
    'System.Windows.Presentation.dll',
    'System.Windows.Input.Manipulations.dll',
    'System.Xaml.dll',
    'WindowsBase.dll',
    'wpfgfx_cor3.dll',
    'WindowsFormsIntegration.dll',
    'PenImc_cor3.dll',
    'D3DCompiler_47_cor3.dll',
    'System.Design.dll',
    'System.Windows.Forms.Design.dll',
    'System.Windows.Forms.Design.Editors.dll',
    'createdump.exe',
    'mscordbi.dll',
    'mscordaccore.dll',
    'Microsoft.DiaSymReader.Native.amd64.dll'
)
foreach ($rel in $prune) {
    $p = Join-Path $stage $rel
    if (Test-Path $p) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
}
Get-ChildItem (Join-Path $stage 'mscordaccore_amd64_*.dll') -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
$zh = Join-Path $stage 'zh-Hans'
if (Test-Path $zh) {
    $wpfResources = @(
        'PresentationCore.resources.dll',
        'PresentationFramework.resources.dll',
        'PresentationUI.resources.dll',
        'ReachFramework.resources.dll',
        'System.Windows.Controls.Ribbon.resources.dll',
        'System.Windows.Input.Manipulations.resources.dll',
        'System.Windows.Presentation.resources.dll',
        'System.Xaml.resources.dll',
        'WindowsBase.resources.dll',
        'WindowsFormsIntegration.resources.dll'
    )
    foreach ($rel in $wpfResources) {
        $p = Join-Path $zh $rel
        if (Test-Path $p) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
    }
}

$tools = Join-Path $stage 'tools\ffmpeg'
New-Item -ItemType Directory -Force -Path $tools | Out-Null
Copy-Item (Join-Path $ffmpegSrc 'bin\ffmpeg.exe') (Join-Path $tools 'ffmpeg.exe') -Force
Copy-Item (Join-Path $ffmpegSrc 'LICENSE.txt') (Join-Path $tools 'LICENSE.txt') -Force

$docsDst = Join-Path $stage 'docs'
New-Item -ItemType Directory -Force -Path $docsDst | Out-Null
Copy-Item (Join-Path $root 'docs\*') $docsDst -Force
Copy-Item (Join-Path $root 'installer\协议摘要.txt') (Join-Path $docsDst '用户协议与免责声明-安装摘要.txt') -Force

$licDst = Join-Path $stage 'licenses'
New-Item -ItemType Directory -Force -Path $licDst | Out-Null
Copy-Item (Join-Path $root 'resources\licenses\*') $licDst -Force
Copy-Item (Join-Path $root 'docs\第三方开源许可.md') (Join-Path $licDst 'README-第三方开源许可.md') -Force

$buildInfo = @(
    "涟音 BiliDown v$version（精简版）",
    "作者：ManYi（LuLu）",
    "邮箱：womanyi2023@outlook.com",
    "构建时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')",
    "界面：Windows Forms（未使用 WinUI 3）",
    "运行时：.NET 8 自包含（win-x64），已裁剪未使用的 WPF 组件",
    "FFmpeg：6.1.1-essentials_build-www.gyan.dev（仅 ffmpeg.exe）",
    "WebView2：使用系统 Evergreen 运行时（不随包分发固定版）",
    "支持系统：Windows 10 1809 ～ Windows 11 26H2（x64）",
    "版权：© 2026 ManYi（LuLu）"
)
Set-Content -LiteralPath (Join-Path $stage 'BUILD-INFO.txt') -Value $buildInfo -Encoding UTF8
Copy-Item (Join-Path $root 'docs\README.md') (Join-Path $stage 'README.md') -Force

$stageFiles = Get-ChildItem -LiteralPath $stage -Recurse -File
Write-Host ("运行目录：{0} 个文件，{1:N1} MiB" -f $stageFiles.Count, (($stageFiles | Measure-Object Length -Sum).Sum / 1MB))

# ---------------------------------------------------------------- 安装包
if (-not $SkipInstaller) {
    Write-Step '编译 Inno Setup 安装包'
    & $iscc (Join-Path $root 'installer\LianyinBiliDown.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup 编译失败' }
    $setup = Join-Path $dist "LianyinBiliDown-$version-Setup-x64.exe"
    Assert-Path $setup '安装包输出'
    Write-Host ("安装包：{0}（{1:N1} MiB）" -f $setup, ((Get-Item $setup).Length / 1MB))
}

# ---------------------------------------------------------------- 绿色包
if (-not $SkipPortable) {
    Write-Step '制作绿色 7z 压缩包'
    if (Test-Path $portableRoot) { Remove-Item -Recurse -Force $portableRoot }
    New-Item -ItemType Directory -Force -Path $portableDir | Out-Null
    robocopy $stage $portableDir /E /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw '复制绿色版文件失败' }
    Set-Content -LiteralPath (Join-Path $portableDir 'portable.flag') -Value 'portable' -Encoding ASCII
    $archive = Join-Path $dist "LianyinBiliDown-$version-win-x64.7z"
    Remove-Item $archive -Force -ErrorAction SilentlyContinue
    Push-Location $portableRoot
    try {
        & $sevenZip a -t7z -mx=9 -mmt=on -bsp1 $archive "LianyinBiliDown-$version-win-x64" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw '7z 压缩失败' }
    } finally { Pop-Location }
    Assert-Path $archive '绿色压缩包输出'
    Write-Host ("绿色包：{0}（{1:N1} MiB）" -f $archive, ((Get-Item $archive).Length / 1MB))
}

# ---------------------------------------------------------------- 校验值
Write-Step '写入校验值'
$files = @()
$setup = Join-Path $dist "LianyinBiliDown-$version-Setup-x64.exe"
$archive = Join-Path $dist "LianyinBiliDown-$version-win-x64.7z"
foreach ($f in @($setup, $archive)) {
    if (Test-Path $f) {
        $h = Get-FileHash -LiteralPath $f -Algorithm SHA256
        $files += ("{0}  {1}" -f $h.Hash.ToLowerInvariant(), (Split-Path $f -Leaf))
    }
}
$files += "SHA256SUMS generated $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Value $files -Encoding UTF8

Write-Step '完成'
Get-ChildItem -LiteralPath $dist | Select-Object Name, @{n = 'MiB'; e = { [math]::Round($_.Length / 1MB, 1) } }, LastWriteTime | Format-Table -AutoSize
