@echo off
rem Run from an x86 Visual Studio developer prompt. Output goes to native\out.
setlocal
cd /d "%~dp0"
if not exist out mkdir out
rem An argument names a second build with a sample character, used only by the tests.
set M=deps\minhook
cl /nologo /EHsc /std:c++20 /W4 /DPINPARTY_SAMPLE /Isrc test\round_test.cpp /Fo:out\ /Fe:out\round_test.exe || exit /b 1
out\round_test.exe || exit /b 1
rc /nologo /fo out\bridge.res src\bridge.rc || exit /b 1
cl /nologo /EHsc /std:c++20 /O2 /MT /W4 /guard:cf /LD /Isrc /I%M%\include src\bridge.cpp ^
 %M%\src\hook.c %M%\src\buffer.c %M%\src\trampoline.c %M%\src\hde\hde32.c out\bridge.res user32.lib gdi32.lib ^
 /Fo:out\ /Fe:out\PinPartyBridge.dll ^
 /link /DEF:bridge.def /DYNAMICBASE /NXCOMPAT /GUARD:CF || exit /b 1
if "%1"=="" exit /b 0
if not exist out\sample mkdir out\sample
cl /nologo /EHsc /std:c++20 /O2 /MT /W4 /LD /DPINPARTY_SAMPLE /Isrc /I%M%\include src\bridge.cpp ^
 %M%\src\hook.c %M%\src\buffer.c %M%\src\trampoline.c %M%\src\hde\hde32.c out\bridge.res user32.lib gdi32.lib ^
 /Fo:out\sample\ /Fe:out\sample\PinPartyBridge.dll /link /DEF:bridge.def || exit /b 1
