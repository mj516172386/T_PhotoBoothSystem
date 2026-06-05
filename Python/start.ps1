$ErrorActionPreference = "Stop"

$python = ".\.venv\Scripts\python.exe"
if (-not (Test-Path $python)) {
    Write-Host "Virtual environment not found. Starting with the system Python for UI preview."
    Write-Host "Run .\install-gpu.ps1 before using portrait matting."
    $python = "python"
}
& $python server.py
