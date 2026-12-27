$ErrorActionPreference = 'Stop'

$root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "未找到 .NET Framework 4.x 编译器：$csc"
}

$sources = Get-ChildItem -LiteralPath (Join-Path $root 'monitor') -Filter '*.cs' -File | ForEach-Object { $_.FullName }
if (-not $sources -or $sources.Count -eq 0) {
    throw "未在 monitor 目录下找到任何 .cs 源文件。"
}

$output = Join-Path $root '用量看板.exe'
$args = @(
    '/nologo',
    '/codepage:65001',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Web.Extensions.dll',
    '/platform:x64',
    '/optimize+',
    '/target:winexe',
    "/out:$output"
) + $sources

& $csc @args
if ($LASTEXITCODE -ne 0) {
    throw "编译失败（退出码：$LASTEXITCODE）。"
}

Write-Host "编译完成：$output"
