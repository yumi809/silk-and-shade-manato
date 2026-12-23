@echo off
chcp 65001 >nul
set PY=python
where python >nul 2>nul || set PY=py
%PY% "%~dp0Tools\manato\web\serve.py" 8080
echo.
pause
