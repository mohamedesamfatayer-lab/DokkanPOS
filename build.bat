@echo off
chcp 65001 >nul
echo ==== بناء DokkanPOS (ملف تشغيل واحد لا يحتاج تثبيت) ====
dotnet publish "%~dp0DokkanPOS.csproj" -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:DebugType=none ^
  -o "%~dp0publish"
if errorlevel 1 (
  echo فشل البناء
  pause
  exit /b 1
)
echo.
echo تم. انسخ الملف publish\DokkanPOS.exe إلى الفلاشة.
pause
