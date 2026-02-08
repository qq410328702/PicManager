@echo off
echo 正在编译 ImageManager...
dotnet build src\ImageManager\ImageManager.csproj -c Debug
if %errorlevel% neq 0 (
    echo 编译失败！
    pause
    exit /b 1
)
echo 编译成功，正在启动...
start "" "src\ImageManager\bin\Debug\net8.0-windows\ImageManager.exe"
