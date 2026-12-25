@echo off
setlocal
pushd "%~dp0.."
if not exist "%LOCALAPPDATA%\JarvisBuild" mkdir "%LOCALAPPDATA%\JarvisBuild"
set "BUILDER=%LOCALAPPDATA%\JarvisBuild\Jarvis.Builder.exe"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /optimize+ /platform:x64 /codepage:65001 /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Web.Extensions.dll /out:"%BUILDER%" build\Builder.cs
if errorlevel 1 exit /b 1
"%BUILDER%" %*
set "RET=%ERRORLEVEL%"
popd
exit /b %RET%
