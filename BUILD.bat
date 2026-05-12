@echo off
echo ============================================
echo  Building DicewareGen.exe (win-x64)
echo ============================================

:: Check dotnet is available
where dotnet >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERROR] .NET SDK not found. Download from https://dotnet.microsoft.com/download
    pause
    exit /b 1
)

dotnet publish DicewareGen.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./publish

if %errorlevel% neq 0 (
    echo [ERROR] Build failed.
    pause
    exit /b 1
)

echo.
echo [OK] Built: publish\DicewareGen.exe
echo.
echo Usage examples:
echo   publish\DicewareGen.exe                         (interactive wizard)
echo   publish\DicewareGen.exe -w 6 -n 2 -s 2 -c      (6 words + 2 digits + 2 specials, capitalized)
echo   publish\DicewareGen.exe -w 4 --sep - --count 5  (4 words, dash separator, 5 passwords)
echo   publish\DicewareGen.exe --minlen 5 --maxlen 8   (words 5-8 chars only)
echo.
pause
