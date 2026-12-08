; AmCAT setup (prototype). Per-user install: no administrator needed for this part.
; Build: makensis -DVERSION=0.1.0 -DSTAGE=<folder with AmCAT.exe and engine/> amcat-setup.nsi
Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"

!ifndef VERSION
  !define VERSION "0.1.0"
!endif
!ifndef STAGE
  !define STAGE "stage"
!endif

Name "AmCAT"
OutFile "AmCAT-Setup-${VERSION}.exe"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\AmCAT"
SetCompressor /SOLID lzma
BrandingText "AmCAT team, Societal Analytics Lab, VU Amsterdam"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "AmCAT"
VIAddVersionKey "FileDescription" "AmCAT setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "CompanyName" "AmCAT team, VU Amsterdam"
VIAddVersionKey "LegalCopyright" "AGPL-3.0"

!define MUI_ICON "..\launcher-wsl\amcat.ico"
!define MUI_UNICON "..\launcher-wsl\amcat.ico"
!define MUI_WELCOMEPAGE_TITLE "Install AmCAT on this PC"
!define MUI_WELCOMEPAGE_TEXT "AmCAT is a tool for searching, analysing and annotating large collections of text.$\r$\n$\r$\nThis setup installs AmCAT for you only. You do not need to type any commands.$\r$\n$\r$\nIf your PC does not have the Windows Subsystem for Linux (WSL) yet, AmCAT asks for an administrator once and then for a restart.$\r$\n$\r$\nAmCAT needs about 10 GB of free disk space and an internet connection for the first start."
!define MUI_FINISHPAGE_RUN "$INSTDIR\AmCAT.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start AmCAT now"
!define MUI_FINISHPAGE_TEXT "AmCAT is installed. You find it in the Start menu.$\r$\n$\r$\nThe first start downloads AmCAT (about 1 GB) and opens it in your browser."

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\AmCAT"

Section "AmCAT"
  ; stop a running launcher before overwriting it
  nsExec::Exec 'taskkill /IM AmCAT.exe /F'
  SetOutPath "$INSTDIR"
  File "${STAGE}\AmCAT.exe"
  File "${STAGE}\AmCAT.exe.config"
  SetOutPath "$INSTDIR\engine"
  File "${STAGE}\engine\amcat-engine.tar.gz"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall AmCAT.exe"
  SetShellVarContext current
  CreateShortCut "$SMPROGRAMS\AmCAT.lnk" "$INSTDIR\AmCAT.exe"
  CreateShortCut "$DESKTOP\AmCAT.lnk" "$INSTDIR\AmCAT.exe"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "AmCAT"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "AmCAT team, VU Amsterdam"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\AmCAT.exe"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall AmCAT.exe"'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  nsExec::Exec 'taskkill /IM AmCAT.exe /F'
  ; AmCAT data lives in the WSL distro "AmCAT". Ask before deleting it.
  MessageBox MB_YESNO|MB_ICONQUESTION "Also delete all AmCAT data on this PC (projects and documents)?$\r$\n$\r$\nChoose No to keep it; a new install of AmCAT will find it again. Backups in Documents\AmCAT backups are never deleted." /SD IDNO IDYES deldata IDNO keepdata
  deldata:
    nsExec::ExecToLog '"$SYSDIR\wsl.exe" --terminate AmCAT'
    nsExec::ExecToLog '"$SYSDIR\wsl.exe" --unregister AmCAT'
    RMDir /r "$LOCALAPPDATA\AmCAT"
    Goto done
  keepdata:
    nsExec::ExecToLog '"$SYSDIR\wsl.exe" --terminate AmCAT'
  done:
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "AmCAT"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\RunOnce" "AmCAT"
  SetShellVarContext current
  Delete "$SMPROGRAMS\AmCAT.lnk"
  Delete "$DESKTOP\AmCAT.lnk"
  Delete "$INSTDIR\AmCAT.exe"
  Delete "$INSTDIR\AmCAT.exe.config"
  RMDir /r "$INSTDIR\engine"
  Delete "$INSTDIR\Uninstall AmCAT.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTKEY}"
SectionEnd
