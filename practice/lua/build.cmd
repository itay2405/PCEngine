@echo off
rem Builds the Lua practice game with every Lua in build\lua\src-*, for x64 and x86
set VC=%ProgramFiles%\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build
cd /d "%~dp0..\..\build\lua"
for %%A in (64 32) do (
  setlocal
  call "%VC%\vcvars%%A.bat" >nul
  for /d %%S in (src-*) do (
    if not exist %%S\o%%A mkdir %%S\o%%A
    cl /nologo /O2 /MT /W0 /MP /c %%S\*.c /Fo%%S\o%%A\ >nul || exit /b 1
    del %%S\o%%A\lua.obj %%S\o%%A\luac.obj %%S\o%%A\print.obj 2>nul
    cl /nologo /O2 /MT /W3 /I %%S "%~dp0host.c" %%S\o%%A\*.obj /Fe:Lua%%S-%%A.exe /Fo:%%S\host%%A.obj || exit /b 1
  )
  endlocal
)
