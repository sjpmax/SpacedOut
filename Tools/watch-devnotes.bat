@echo off
rem Double-click to start the F1 dev-notes watcher.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0watch-devnotes.ps1"
pause
