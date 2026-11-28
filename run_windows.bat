@echo off
rem  WANDERER: THE ABYSS launcher.
rem  First run: sets up Python + the Ursina engine (needs internet once, takes a minute).
rem  After that: starts the game straight away, without a command window.
cd /d "%~dp0"

rem ---- fast path: everything is already installed -> launch and close this window
if exist ".venv\wanderer_ready.txt" if exist ".venv\Scripts\pythonw.exe" (
  start "" ".venv\Scripts\pythonw.exe" main.py
  exit /b 0
)

echo ============================================
echo   WANDERER: THE ABYSS  -  first-time setup
echo ============================================
set PYV=
for %%V in (3.12 3.11 3.10) do (
  if not defined PYV (
    py -%%V --version >nul 2>&1
    if not errorlevel 1 set PYV=%%V
  )
)
if not defined PYV (
  echo Python 3.10 - 3.12 was not found. Open cmd and run:  py install 3.12
  echo Then run this file again.
  pause
  exit /b 1
)
echo Using Python %PYV%
if exist .venv\pyvenv.cfg (
  findstr /C:"version = %PYV%" .venv\pyvenv.cfg >nul 2>&1
  if errorlevel 1 rmdir /s /q .venv
)
if not exist .venv ( py -%PYV% -m venv .venv )
echo Installing the Ursina engine (only this once)...
".venv\Scripts\python.exe" -m pip install --quiet --upgrade pip
".venv\Scripts\python.exe" -m pip install --quiet -r requirements.txt
if errorlevel 1 (
  echo.
  echo Installing failed. Check your internet connection and run this file again.
  pause
  exit /b 1
)
echo ready> ".venv\wanderer_ready.txt"

rem ---- desktop shortcut so next time you just double-click the icon
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0make_shortcut.ps1" >nul 2>&1

echo Setup done. Starting the game - next time just double-click "Wanderer - The Abyss" on your desktop.
start "" ".venv\Scripts\pythonw.exe" main.py
ping -n 3 127.0.0.1 >nul
exit /b 0
