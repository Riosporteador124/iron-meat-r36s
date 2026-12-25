@echo off
setlocal
set "port=%~dp0ironmeat-pc"
set "py=%port%\tools\windows\python\python.exe"
if not exist "%py%" (
    echo Extrae el ZIP completo antes de abrir este archivo.
    goto :error
)
"%py%" -B -u "%port%\preparar_windows.py" %*
set "result=%errorlevel%"
if "%~1"=="--check" exit /b %result%
if not "%result%"=="0" goto :error
echo.
echo Ya puedes copiar Iron Meat.sh y la carpeta ironmeat-pc a Ports.
pause
exit /b 0
:error
echo.
echo La preparacion esta pendiente. Revisa el mensaje anterior y vuelve a abrir el CMD.
pause
exit /b 1
