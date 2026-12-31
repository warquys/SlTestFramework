@echo off
rem Formats every .md file of this folder following markdownlint (https://github.com/DavidAnson/markdownlint),
rem then lists what could not be fixed automatically. Needs Node.js.
rem   1. Prettier aligns tables and normalizes lists and emphasis (markdownlint cannot align tables).
rem   2. markdownlint fixes what it can and reports the rest. Settings: .markdownlint-cli2.jsonc.
rem Pass --check to only report, without changing any file.
pushd "%~dp0"
if "%~1"=="--check" (
    call npx --yes prettier@3.9.9 --check "**/*.md" --prose-wrap preserve --end-of-line auto
    call npx --yes markdownlint-cli2@0.23.3 "**/*.md"
) else (
    call npx --yes prettier@3.9.9 --write "**/*.md" --prose-wrap preserve --end-of-line auto --log-level warn
    call npx --yes markdownlint-cli2@0.23.3 --fix "**/*.md"
)
set result=%ERRORLEVEL%
popd
exit /b %result%
