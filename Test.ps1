param([string]$Drive)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $PSScriptRoot ('UsbTests-' + [Guid]::NewGuid().ToString('N') + '.exe')
Push-Location -LiteralPath $PSScriptRoot
try {
    & $compiler /nologo /platform:x64 /target:exe /main:Tests "/out:$exe" /r:System.Management.dll /r:Microsoft.CSharp.dll Device.cs OfficeFiles.cs Occupants.cs Program.cs WindowStyle.cs Tray.cs Integration.cs Test.cs
    if ($LASTEXITCODE -ne 0) { throw '测试编译失败。' }
    if ($Drive) { & $exe $Drive } else { & $exe }
    if ($LASTEXITCODE -ne 0) { throw '验证失败。' }
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}
