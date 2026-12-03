@echo off
rem Teste puis reconstruit dist\Launcher.exe (exe unique portable). A lancer apres CHAQUE modification du code.
rem   build.cmd          tests + exe
rem   build.cmd notest   exe seulement
setlocal
cd /d "%~dp0"

if /i not "%~1"=="notest" (
  dotnet test tests\Launcher.Tests\Launcher.Tests.csproj -nologo -v q || exit /b 1
)

set "OUT=%TEMP%\clauncher-publish"
if exist "%OUT%" rmdir /s /q "%OUT%"
dotnet publish src\Launcher\Launcher.csproj -c Release -nologo -v q -o "%OUT%" || exit /b 1
if not exist dist mkdir dist
copy /y "%OUT%\Launcher.exe" dist\Launcher.exe >nul || exit /b 1
rmdir /s /q "%OUT%"
echo OK : dist\Launcher.exe reconstruit.
