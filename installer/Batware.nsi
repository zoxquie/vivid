; Batware installer (NSIS 3). Built by build.sh / the release workflow:
;   makensis -DVERSION=4.0.0 installer/Batware.nsi      -> bin/Batware-Setup.exe
;
; Installs for the current user only (no admin prompt) into %LOCALAPPDATA%\Programs\Batware,
; so the built-in updater can still swap the exe in place. Adds Start menu and desktop shortcuts,
; an optional "Start with Windows" entry, and an entry in Settings > Apps for uninstalling.
; Settings in %AppData%\Vivid are left alone on uninstall.
;
; An install from before 4.0 (under the app's previous name) is moved over: shortcuts and startup
; choices are kept, its own files and its entry in Settings > Apps are removed. The app starts this
; by itself after updating, with /S /MOVED=open or /S /MOVED=tray.

Unicode true
!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!define APPNAME   "Batware"
!define EXENAME   "Batware.exe"
!define UNINSTROOT "Software\Microsoft\Windows\CurrentVersion\Uninstall"
!define UNINSTKEY "${UNINSTROOT}\Batware"
!define RUNKEY    "Software\Microsoft\Windows\CurrentVersion\Run"
!define OLDNAME   "Fjord Vision"
!define OLDKEY    "${UNINSTROOT}\FjordVision"
!define PINS      "$APPDATA\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"

Name "${APPNAME}"
OutFile "..\bin\Batware-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${APPNAME}"
InstallDirRegKey HKCU "${UNINSTKEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "${APPNAME} ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APPNAME}"
VIAddVersionKey "CompanyName" "${APPNAME}"
VIAddVersionKey "FileDescription" "${APPNAME} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "${APPNAME}"

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!define MUI_ICON   "..\assets\batware.ico"
!define MUI_UNICON "..\assets\batware.ico"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXENAME}"
!define MUI_FINISHPAGE_RUN_TEXT "Open ${APPNAME} now"

!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Var OldDir
Var Moved

; Asks a running copy to quit (it restores normal colors as it closes).
!macro QuitRunningCopy
  System::Call 'user32::RegisterWindowMessageW(w "Vivid.Quit") i .r0'
  System::Call 'user32::PostMessageW(p 0xFFFF, i r0, p 0, p 0)'
!macroend

; A running exe can't be opened for writing: wait until it can (up to 10 s).
!macro WaitForExe FILE
  StrCpy $1 0
  ${Do}
    Sleep 500
    IntOp $1 $1 + 1
    ${IfNot} ${FileExists} "${FILE}"
      ${ExitDo}
    ${EndIf}
    ClearErrors
    FileOpen $2 "${FILE}" a
    ${IfNot} ${Errors}
      FileClose $2
      ${ExitDo}
    ${EndIf}
  ${LoopUntil} $1 >= 20
!macroend

Section "${APPNAME} (required)" SecApp
  SectionIn RO
  !insertmacro QuitRunningCopy
  !insertmacro WaitForExe "$INSTDIR\${EXENAME}"
  ${If} $OldDir != ""
    !insertmacro WaitForExe "$OldDir\${OLDNAME}.exe"
  ${EndIf}
  SetOutPath "$INSTDIR"
  Delete "$INSTDIR\${EXENAME}.old"
  Delete "$INSTDIR\${EXENAME}.download"
  File "/oname=${EXENAME}" "..\bin\Vivid.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateShortcut "$SMPROGRAMS\${APPNAME}.lnk" "$INSTDIR\${EXENAME}"

  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayName"     "${APPNAME}"
  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayVersion"  "${VERSION}"
  WriteRegStr   HKCU "${UNINSTKEY}" "Publisher"       "${APPNAME}"
  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayIcon"     "$INSTDIR\${EXENAME}"
  WriteRegStr   HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr   HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" 4096
SectionEnd

Section "Desktop shortcut" SecDesktop
  CreateShortcut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXENAME}"
SectionEnd

; Same Run entry the app's own "Start with Windows" toggle writes; the app picks it up and
; shows the toggle as on. Starts in the tray so your filters come back without a window.
Section "Start with Windows (in the tray)" SecStartup
  WriteRegStr HKCU "${RUNKEY}" "Vivid" '"$INSTDIR\${EXENAME}" --tray'
SectionEnd

; The copy under the previous name: only the files its own installer and updater put there.
Section "-Move the old copy"
  ${If} $OldDir != ""
    Delete "$SMPROGRAMS\${OLDNAME}.lnk"
    Delete "$DESKTOP\${OLDNAME}.lnk"
    ; a taskbar pin keeps its place and now opens this one
    ${If} ${FileExists} "${PINS}\${OLDNAME}.lnk"
      CreateShortcut "${PINS}\${OLDNAME}.lnk" "$INSTDIR\${EXENAME}"
    ${EndIf}
    ${If} $OldDir != $INSTDIR
      Delete "$OldDir\${OLDNAME}.exe"
      Delete "$OldDir\${OLDNAME}.exe.old"
      Delete "$OldDir\${OLDNAME}.exe.download"
      Delete "$OldDir\Uninstall.exe"
      RMDir "$OldDir"
    ${EndIf}
    DeleteRegKey HKCU "${OLDKEY}"
  ${EndIf}
SectionEnd

; Installing over an existing copy keeps your choices: if you removed the desktop shortcut or
; turned Start with Windows off, those boxes start unticked.
Function .onInit
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/MOVED=" $Moved
  ReadRegStr $OldDir HKCU "${OLDKEY}" "InstallLocation"
  ${If} $OldDir != ""
  ${AndIfNot} ${FileExists} "$OldDir\${OLDNAME}.exe"
    StrCpy $OldDir ""
  ${EndIf}
  ReadRegStr $0 HKCU "${UNINSTKEY}" "InstallLocation"
  ${If} $0 != ""
  ${OrIf} $OldDir != ""
    ${IfNot} ${FileExists} "$DESKTOP\${APPNAME}.lnk"
    ${AndIfNot} ${FileExists} "$DESKTOP\${OLDNAME}.lnk"
      !insertmacro UnselectSection ${SecDesktop}
    ${EndIf}
    ReadRegStr $0 HKCU "${RUNKEY}" "Vivid"
    ${If} $0 == ""
      !insertmacro UnselectSection ${SecStartup}
    ${EndIf}
  ${EndIf}
FunctionEnd

Function .onInstSuccess
  ${If} $Moved == "tray"
    Exec '"$INSTDIR\${EXENAME}" --tray --moved'
  ${ElseIf} $Moved == "open"
    Exec '"$INSTDIR\${EXENAME}" --moved'
  ${EndIf}
FunctionEnd

Section "Uninstall"
  !insertmacro QuitRunningCopy
  !insertmacro WaitForExe "$INSTDIR\${EXENAME}"
  ; put back the Windows settings the Boost page changed
  ExecWait '"$INSTDIR\${EXENAME}" --undo-boost'
  DeleteRegValue HKCU "${RUNKEY}" "Vivid"
  Delete "$SMPROGRAMS\${APPNAME}.lnk"
  Delete "$DESKTOP\${APPNAME}.lnk"
  Delete "$INSTDIR\${EXENAME}"
  Delete "$INSTDIR\${EXENAME}.old"
  Delete "$INSTDIR\${EXENAME}.download"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTKEY}"
SectionEnd
