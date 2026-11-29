@echo off
setlocal
cd /d "%~dp0"
echo Starting Hanger Recommendations API...
dotnet run --project "Services\Recommendations\Recommendations.Api\Recommendations.Api.csproj" --launch-profile http
pause
