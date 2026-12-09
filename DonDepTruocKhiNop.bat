@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo ================================================================
echo   BookStore - Don dep source code truoc khi nop bai
echo   Xoa cac thu muc sinh ra khi build: bin, obj, .vs, TestResults
echo   (Ma nguon, bao cao, database script KHONG bi xoa)
echo ================================================================
echo.
echo Hay DONG Visual Studio / VS Code va ung dung Web, Desktop truoc.
set /p ok=Go Y roi Enter de don dep:
if /I not "%ok%"=="Y" (
    echo Da huy.
    pause
    exit /b
)

for /d /r %%d in (bin obj TestResults) do (
    if exist "%%d" (
        echo Xoa %%d
        rmdir /s /q "%%d"
    )
)
if exist ".vs" rmdir /s /q ".vs"
del /s /q *.user >nul 2>&1

echo.
echo Da don dep xong. Mo lai bang Visual Studio va bam F5 se tu build lai.
pause
