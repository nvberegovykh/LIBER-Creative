@echo off
setlocal
call "%~dp0INSTALL_REVEX.cmd" %*
exit /b %errorlevel%
