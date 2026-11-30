@echo off
REM Compila o DiskStorage.exe usando o compilador C# que ja vem no Windows (.NET Framework 4.x)
cd /d "%~dp0"

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo Compilador nao encontrado. Instale o .NET Framework 4.8.
    pause
    exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 /win32manifest:app.manifest /win32icon:icone.ico /out:DiskStorage.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll DiskStorage.cs

if exist DiskStorage.exe (
    echo.
    echo Pronto! DiskStorage.exe criado nesta pasta.
) else (
    echo.
    echo Falha na compilacao.
)
pause
