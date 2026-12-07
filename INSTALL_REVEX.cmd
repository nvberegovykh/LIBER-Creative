@echo off
setlocal
call "%~dp0desktop\REVEX-Local\INSTALL_REVEX.cmd" %*
exit /b %errorlevel%
