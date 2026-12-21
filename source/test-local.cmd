@echo off
call "%~dp0..\tests\test-local.cmd" %*
exit /b %ERRORLEVEL%
