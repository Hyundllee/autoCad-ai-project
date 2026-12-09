# AI CAD Assistant — 플러그인 빌드 + 번들 만들기 (+ 선택: 설치)
#
#   powershell -ExecutionPolicy Bypass -File .\build-bundle.ps1            # 빌드 + 번들
#   powershell -ExecutionPolicy Bypass -File .\build-bundle.ps1 -Install   # 빌드 + 번들 + 내 PC에 설치
#
# 필요: .NET 10 SDK (net48 / net8 / net10 세 가지를 한 번에 빌드)

param([switch]$Install)
$ErrorActionPreference = "Stop"
$here    = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj    = Join-Path $here "AiCad.Plugin\AiCad.Plugin.csproj"
$outRoot = Join-Path $here "out"
$bundle  = Join-Path $outRoot "AiCadAssistant.bundle"

Write-Host "1) 빌드 (2023-2024 / 2025-2026 / 2027)..." -ForegroundColor Cyan
dotnet build $proj -c Release
if ($LASTEXITCODE -ne 0) { throw "빌드 실패. 위 오류 메시지를 확인하세요." }

Write-Host "2) 번들 만들기..." -ForegroundColor Cyan
if (Test-Path $bundle) { Remove-Item $bundle -Recurse -Force }
$map = @{ "net48" = "R24"; "net8.0-windows" = "R25"; "net10.0-windows" = "R26" }
foreach ($tf in $map.Keys) {
    $src = Join-Path $here "AiCad.Plugin\bin\x64\Release\$tf"
    if (-not (Test-Path $src)) { $src = Join-Path $here "AiCad.Plugin\bin\Release\$tf" }
    $dst = Join-Path $bundle ("Contents\" + $map[$tf])
    New-Item -ItemType Directory -Force -Path $dst | Out-Null
    Copy-Item (Join-Path $src "AiCad.Plugin.dll") $dst
    $pdb = Join-Path $src "AiCad.Plugin.pdb"
    if (Test-Path $pdb) { Copy-Item $pdb $dst }
}
Copy-Item (Join-Path $here "bundle\PackageContents.xml") $bundle
Write-Host "   번들: $bundle" -ForegroundColor Green

if ($Install) {
    Write-Host "3) 설치..." -ForegroundColor Cyan
    $plugins = Join-Path $env:APPDATA "Autodesk\ApplicationPlugins"
    New-Item -ItemType Directory -Force -Path $plugins | Out-Null
    $target = Join-Path $plugins "AiCadAssistant.bundle"
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Copy-Item $bundle $plugins -Recurse
    Write-Host "   설치됨: $target" -ForegroundColor Green
    Write-Host "   AutoCAD를 다시 시작하면 자동으로 로드됩니다 (실행 중이면 껐다 켜세요)." -ForegroundColor Yellow
}
