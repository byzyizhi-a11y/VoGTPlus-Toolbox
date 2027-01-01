@echo off
rem Build VoGT+ Toolbox / VoGT+ Driver Installer (uses csc from .NET Framework 4.x)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\build.ps1" %*
