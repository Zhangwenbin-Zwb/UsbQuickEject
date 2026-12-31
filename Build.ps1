# 从源代码生成便携版和源码 ZIP。不会启动程序或写入 Windows 启动项。
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '需要 64 位 Windows 和 .NET Framework 4.8 编译工具。' }
$src = @('AssemblyInfo.cs','Device.cs','OfficeFiles.cs','Integration.cs','Occupants.cs','Program.cs','Tray.cs','WindowStyle.cs')
$files = $src + @('app.manifest','UsbQuickEject.ico','Test.cs','Test.ps1','Build.ps1',
                  '.gitattributes','.gitignore','README.md','README.en.md','Usage.txt','LICENSE',
                  'Banner.svg','Tray.png','Busy.png','Preview.png',
                  'CONTRIBUTING.md','CONTRIBUTING.en.md','pull_request_template.md')
$outDir = Join-Path $PSScriptRoot 'dist'
$exe = Join-Path $outDir 'UsbQuickEject.exe'
$license = Join-Path $PSScriptRoot 'LICENSE'
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem

function Write-ReleaseZip([string]$Path, [string]$Root, [hashtable]$Entries) {
    $temp = $Path + '.' + [Guid]::NewGuid().ToString('N') + '.partial'
    try {
        $zip = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($name in ($Entries.Keys | Sort-Object)) {
                $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $Entries[$name], "$Root/$name")
            }
        } finally { $zip.Dispose() }
        Move-Item -LiteralPath $temp -Destination $Path -Force
    } finally {
        if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
    }
}

$source = @{}
foreach ($name in $files) {
    $file = Join-Path $PSScriptRoot $name
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "源码缺少 $name" }
    $source[$name] = $file
}
[IO.Directory]::CreateDirectory($outDir) | Out-Null
Push-Location -LiteralPath $PSScriptRoot
try {
    & $compiler /nologo /optimize+ /platform:x64 /target:winexe "/out:$exe" /win32icon:UsbQuickEject.ico /win32manifest:app.manifest /r:System.Management.dll /r:Microsoft.CSharp.dll @src
    if ($LASTEXITCODE -ne 0) { throw '编译失败。请确认 dist 中的程序已退出。' }
} finally { Pop-Location }
$v = (Get-Item -LiteralPath $exe).VersionInfo
$tag = 'UsbQuickEject-v{0}.{1}.{2}' -f $v.FileMajorPart,$v.FileMinorPart,$v.FileBuildPart
$portable = Join-Path $outDir "$tag-win-x64-portable.zip"
$code = Join-Path $outDir "$tag-source.zip"
Write-ReleaseZip $portable 'UsbQuickEject' @{
    'UsbQuickEject.exe' = $exe
    'Usage.txt' = $source['Usage.txt']
    'LICENSE.txt' = $license
}
Write-ReleaseZip $code $tag $source
$hashes = foreach ($archive in $portable,$code) {
    $hash = Get-FileHash -LiteralPath $archive -Algorithm SHA256
    '{0}  {1}' -f $hash.Hash.ToLowerInvariant(),[IO.Path]::GetFileName($archive)
}
[IO.File]::WriteAllLines((Join-Path $outDir 'SHA256SUMS.txt'), [string[]]$hashes, [Text.Encoding]::ASCII)
Write-Output $hashes
