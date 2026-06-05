$ErrorActionPreference = "Stop"

$python = ".\.venv\Scripts\python.exe"
if (-not (Test-Path $python)) {
    throw "GPU virtual environment not found. Run install-gpu.bat first."
}

$projectRoot = (Resolve-Path ".").Path
$appName = -join @([char]0x65F6, [char]0x5149, [char]0x5370, [char]0x8BB0)
$buildId = Get-Date -Format "yyyyMMdd-HHmmss"
$releaseRoot = Join-Path $projectRoot "releases"
$releaseDir = Join-Path $releaseRoot $buildId
$workDir = Join-Path (Join-Path $projectRoot "build") $buildId
$appDir = Join-Path $releaseDir $appName
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

& $python -m PyInstaller --version | Out-Null
if ($LASTEXITCODE -ne 0) {
    & $python -m pip install "pyinstaller>=6.0"
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to install PyInstaller."
    }
}

& $python -m PyInstaller --noconfirm --clean --distpath $releaseDir --workpath $workDir .\photo-kiosk.spec
if ($LASTEXITCODE -ne 0) {
    throw "Failed to build Windows EXE."
}

$modelSource = ".\models"
$modelTarget = Join-Path $appDir "models"
if (Test-Path $modelSource) {
    New-Item -ItemType Directory -Force -Path $modelTarget | Out-Null
    Copy-Item -Path "$modelSource\*" -Destination $modelTarget -Recurse -Force
}

$latestFile = Join-Path $releaseRoot "LATEST.txt"
Set-Content -LiteralPath $latestFile -Value $appDir -Encoding UTF8

Write-Host ""
Write-Host "Windows application built successfully:"
Write-Host "  Open releases\LATEST.txt to find the latest delivery folder."
