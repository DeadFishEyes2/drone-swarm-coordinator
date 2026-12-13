@echo off
rem Starts the PATR Recon CV server (YOLO) on http://127.0.0.1:8765.
rem Leave this window open while the Unity replay runs; press K in the viewer if Unity was started first.
cd /d "%~dp0"
python cv_server.py %*
pause
