$ErrorActionPreference = "Stop"

$python = "python"
if (Get-Command py -ErrorAction SilentlyContinue) {
    $python = "py"
}

Write-Host "Creating Python 3.12 virtual environment..."
& $python -3.12 -m venv .venv
if ($LASTEXITCODE -ne 0) {
    throw "Python 3.12 is required for the GPU matting environment. Install Python 3.12, then run this script again."
}

& .\.venv\Scripts\python.exe -m pip install --upgrade pip
& .\.venv\Scripts\python.exe -m pip install -r requirements.txt
Write-Host ""
Write-Host "GPU dependencies installed. Run .\start.bat to launch the kiosk."
