# Drawing Check Assistant External

This is the safer first deployment mode.

It does not register a SOLIDWORKS add-in and does not load during SOLIDWORKS startup. Open SOLIDWORKS and a drawing first, then run the EXE.

## Usage

1. Start SOLIDWORKS.
2. Open one `.slddrw` drawing.
3. Run `DrawingCheckAssistant.External.exe`.
4. Review red and yellow check results.
5. Use the filters to review errors, warnings, and passed checks.

Rules are loaded from `drawing-check-rules.json` in the same folder as the EXE.
The rules file is reloaded for every check and is not overwritten by normal builds.
