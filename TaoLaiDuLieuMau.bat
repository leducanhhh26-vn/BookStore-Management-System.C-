@echo off
chcp 65001 >nul
echo ================================================================
echo   BookStore - Tao lai du lieu mau (100 dau sach, don hang 30 ngay gan nhat)
echo   Chay file nay vao hom truoc buoi demo de Dashboard co so lieu moi.
echo   CANH BAO: toan bo du lieu hien tai trong BookStoreDb se bi XOA.
echo ================================================================
echo.
echo Hay DONG ung dung Web va ung dung Desktop truoc khi tiep tuc.
set /p ok=Go Y roi Enter de xoa va tao lai du lieu:
if /I not "%ok%"=="Y" (
    echo Da huy.
    pause
    exit /b
)

rem Xoa database tren LocalDB (doi ten server neu dung SQL Server khac trong appsettings.json)
sqlcmd -S "(localdb)\MSSQLLocalDB" -b -Q "IF DB_ID('BookStoreDb') IS NOT NULL BEGIN ALTER DATABASE BookStoreDb SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE BookStoreDb; END"
if errorlevel 1 (
    echo Khong xoa duoc database. Kiem tra SQL Server LocalDB va cong cu sqlcmd.
    pause
    exit /b 1
)

echo.
echo Da xoa database. Lan chay Web hoac Desktop tiep theo se tu tao lai du lieu mau.
pause
