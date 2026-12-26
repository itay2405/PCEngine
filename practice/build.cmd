@echo off
rem Builds the practice game for x64 and x86 into build\practice
rem any edition of Visual Studio 2022 or its Build Tools, with the C++ part
set VC=
for /f "usebackq delims=" %%V in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set VC=%%V\VC\Auxiliary\Build
if not defined VC echo Visual Studio's C++ tools are missing. Install the workload "Desktop development with C++". & exit /b 1
if not exist "%~dp0..\build\practice" mkdir "%~dp0..\build\practice"
cd /d "%~dp0..\build\practice"
for %%A in (64 32) do (
  setlocal
  call "%VC%\vcvars%%A.bat" >nul
  cl /nologo /O2 /EHsc /GR /MT /W3 "%~dp0practice.cpp" /Fe:Practice%%A.exe /Fo:p%%A.obj /link /SUBSYSTEM:WINDOWS user32.lib gdi32.lib || exit /b 1
  cl /nologo /O2 /EHsc /GR /MT /W3 "%~dp0workshop.cpp" /Fe:Workshop%%A.exe /Fo:w%%A.obj /link /SUBSYSTEM:WINDOWS user32.lib gdi32.lib || exit /b 1
  if not exist next mkdir next
  cl /nologo /O2 /EHsc /GR /MT /W3 /DNEXT "%~dp0practice.cpp" /Fe:next\Practice%%A.exe /Fo:n%%A.obj /link /SUBSYSTEM:WINDOWS user32.lib gdi32.lib || exit /b 1
  if not exist later mkdir later
  cl /nologo /O2 /EHsc /GR /MT /W3 /DLATER "%~dp0practice.cpp" /Fe:later\Practice%%A.exe /Fo:l%%A.obj /link /SUBSYSTEM:WINDOWS user32.lib gdi32.lib || exit /b 1
  rem the functions the decompiler is tested on; only for the self-test
  cl /nologo /O2 /EHsc /MT /W3 "%~dp0sums.cpp" /Fe:Sums%%A.exe /Fo:s%%A.obj || exit /b 1
  rem the same with its names in a .pdb file next to it
  if not exist named mkdir named
  cl /nologo /O2 /EHsc /MT /W3 /Zi /Fd:named\c%%A.pdb "%~dp0sums.cpp" /Fe:named\Sums%%A.exe /Fo:named\s%%A.obj /link /DEBUG /INCREMENTAL:NO /OPT:REF /PDB:named\Sums%%A.pdb || exit /b 1
  rem loads the scripting runtime of an installed Unity game by itself; only for the self-test
  cl /nologo /O2 /EHsc /MT /W3 "%~dp0host.cpp" /Fe:Host%%A.exe /Fo:h%%A.obj || exit /b 1
  rem memory laid out like an Unreal game's; only for the self-test
  if %%A==64 cl /nologo /O2 /EHsc /MT /W3 /std:c++17 /D_CRT_SECURE_NO_WARNINGS "%~dp0unreal.cpp" /Fe:Unreal%%A.exe /Fo:u%%A.obj || exit /b 1
  rem plays the game's part for Larian's story engine, with the library and story of an installed game; only for the self-test
  if %%A==64 cl /nologo /O2 /EHsc /MT /W3 /std:c++17 /D_CRT_SECURE_NO_WARNINGS "%~dp0osiris.cpp" /Fe:Osiris%%A.exe /Fo:o%%A.obj || exit /b 1
  rem the same for the RE Engine, in the version it is told
  if %%A==64 cl /nologo /O2 /EHsc /MT /W3 /std:c++17 /D_CRT_SECURE_NO_WARNINGS "%~dp0re.cpp" /Fe:Re%%A.exe /Fo:r%%A.obj || exit /b 1
  rem and for REDengine 4; it writes the list of places beside itself, as the game has one
  if %%A==64 cl /nologo /O2 /EHsc /MT /W3 /std:c++17 /D_CRT_SECURE_NO_WARNINGS "%~dp0red.cpp" /Fe:Red%%A.exe /Fo:d%%A.obj || exit /b 1
  endlocal
)
