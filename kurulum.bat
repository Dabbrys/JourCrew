@echo off
chcp 65001 >nul
cd /d "%~dp0"
where py >nul 2>nul || (echo Python bulunamadi. python.org'dan Python 3.12 kurun ve "Add to PATH" secin. & pause & exit /b 1)
if not exist .venv py -3 -m venv .venv
call .venv\Scripts\activate.bat
python -m pip install --upgrade pip
pip install -r requirements.txt || (pause & exit /b 1)
python model_indir.py || (pause & exit /b 1)
echo.
echo Kurulum tamam. Simdi baslat.bat ile calistirabilirsiniz.
pause
