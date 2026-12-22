; Fjord Vision installer (NSIS 3). Built by build.sh / the release workflow:
;   makensis -DVERSION=2.0.1 installer/FjordVision.nsi      -> bin/Fjord-Vision-Setup.exe
;
; Installs for the current user only (no admin prompt) into %LOCALAPPDATA%\Programs\Fjord Vision,
; so the built-in updater can still swap the exe in place. Adds Start menu and desktop shortcuts,
; an optional "Start with Windows" entry, and an entry in Settings > Apps for uninstalling.
; Settings in %AppData%\Vivid are left alone on uninstall.

Unicode true
!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!define APPNAME   "Fjord Vision"
!define EXENAME   "Fjord Vision.exe"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\FjordVision"
!define RUNKEY    "Software\Microsoft\Windows\CurrentVersion\Run"

Name "${APPNAME}"
OutFile "..\bin\Fjord-Vision-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${APPNAME}"
InstallDirRegKey HKCU "${UNINSTKEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "fjord.wtf"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APPNAME}"
VIAddVersionKey "CompanyName" "fjord.wtf"
VIAddVersionKey "FileDescription" "${APPNAME} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "fjord.wtf"

!include "MUI2.nsh"
!include "LogicLib.nsh"
!define MUI_ICON   "..\assets\fjord-vision.ico"
!define MUI_UNICON "..\assets\fjord-vision.ico"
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

; Asks a running copy to quit (it restores normal colors as it closes) so its exe can be replaced.
!macro QuitRunningCopy
  System::Call 'user32::RegisterWindowMessageW(w "Vivid.Quit") i .r0'
  System::Call 'user32::PostMessageW(p 0xFFFF, i r0, p 0, p 0)'
  ; A running exe can't be opened for writing: wait until it can (up to 10 s).
  StrCpy $1 0
  ${Do}
    Sleep 500
    IntOp $1 $1 + 1
    ${IfNot} ${FileExists} "$INSTDIR\${EXENAME}"
      ${ExitDo}
    ${EndIf}
    ClearErrors
    FileOpen $2 "$INSTDIR\${EXENAME}" a
    ${IfNot} ${Errors}
      FileClose $2
      ${ExitDo}
    ${EndIf}
  ${LoopUntil} $1 >= 20
!macroend

Section "${APPNAME} (required)" SecApp
  SectionIn RO
  !insertmacro QuitRunningCopy
  SetOutPath "$INSTDIR"
  Delete "$INSTDIR\${EXENAME}.old"
  Delete "$INSTDIR\${EXENAME}.download"
  File "/oname=${EXENAME}" "..\bin\Vivid.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateShortcut "$SMPROGRAMS\${APPNAME}.lnk" "$INSTDIR\${EXENAME}"

  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayName"     "${APPNAME}"
  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayVersion"  "${VERSION}"
  WriteRegStr   HKCU "${UNINSTKEY}" "Publisher"       "fjord.wtf"
  WriteRegStr   HKCU "${UNINSTKEY}" "URLInfoAbout"    "https://fjord.wtf"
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

; Installing over an existing copy keeps your choices: if you removed the desktop shortcut or
; turned Start with Windows off, those boxes start unticked.
Function .onInit
  ReadRegStr $0 HKCU "${UNINSTKEY}" "InstallLocation"
  ${If} $0 != ""
    ${IfNot} ${FileExists} "$DESKTOP\${APPNAME}.lnk"
      !insertmacro UnselectSection ${SecDesktop}
    ${EndIf}
    ReadRegStr $0 HKCU "${RUNKEY}" "Vivid"
    ${If} $0 == ""
      !insertmacro UnselectSection ${SecStartup}
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "Uninstall"
  !insertmacro QuitRunningCopy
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
