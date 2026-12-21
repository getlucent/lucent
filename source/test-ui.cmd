@echo off
call "%~dp0..\tests\test-ui.cmd" %*
exit /b %ERRORLEVEL%
