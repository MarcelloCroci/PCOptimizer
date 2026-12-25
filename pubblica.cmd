@echo off
rem Crea dist\PCOptimizer.exe: un solo file, funziona anche senza .NET installato.
rem Uso: pubblica.cmd [versione]
cd /d "%~dp0"
set "VERSIONE=%~1"
if "%VERSIONE%"=="" set "VERSIONE=0.0.0-dev"
dotnet publish src\PCOptimizer.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:Version=%VERSIONE% -o dist
