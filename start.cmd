@echo off
cd /d "%~dp0"
dotnet run --project Trail.csproj --urls http://127.0.0.1:5187
pause

