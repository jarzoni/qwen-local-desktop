@echo off
set "PROJECT_DIR=%~dp0"
if "%~1"=="" (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%PROJECT_DIR%Remove-WorkspaceFolder.ps1"
) else (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%PROJECT_DIR%Remove-WorkspaceFolder.ps1" -Path "%~1"
)
pause
