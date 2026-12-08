; AmCAT setup (prototype). Per-user install, no administrator. Contains both routes:
; the simple route (runs directly on Windows) and the Linux engine for WSL (used only when chosen).
; Build: makensis -DVERSION=0.3.0 -DSTAGE=<folder with AmCAT.exe and engine/> amcat-setup.nsi
Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"

!ifndef VERSION
  !define VERSION "0.3.0"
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

!define MUI_ICON "..\launcher\amcat.ico"
!define MUI_UNICON "..\launcher\amcat.ico"
!define MUI_WELCOMEPAGE_TITLE "Install AmCAT on this PC"
!define MUI_WELCOMEPAGE_TEXT "AmCAT is a tool for searching, analysing and annotating large collections of text.$\r$\n$\r$\nThis setup installs AmCAT for you only. You do not need to type any commands.$\r$\n$\r$\nNo administrator rights and no restart are needed. (An optional Linux engine based on WSL can be switched on later in AmCAT under More...)$\r$\n$\r$\nAmCAT needs about 1 GB of disk space plus room for your documents."
!define MUI_FINISHPAGE_RUN "$INSTDIR\AmCAT.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start AmCAT now"
!define MUI_FINISHPAGE_TEXT "AmCAT is installed. You find it in the Start menu.$\r$\n$\r$\nIt opens in your browser at http://localhost and keeps running in the tray (bottom right of the screen)."

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\AmCAT"

Section "AmCAT"
  nsExec::Exec 'taskkill /IM AmCAT.exe /F'
  Sleep 1500
  RMDir /r "$INSTDIR\runtime"
  RMDir /r "$INSTDIR\app"
  SetOutPath "$INSTDIR"
  File "${STAGE}\AmCAT.exe"
  File "${STAGE}\AmCAT.exe.config"
  File /r "${STAGE}\runtime"
  File /r "${STAGE}\app"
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
  ; The launcher's job object stops Elasticsearch, the AmCAT server and the web server with it.
  nsExec::Exec 'taskkill /IM AmCAT.exe /F'
  Sleep 3000
  MessageBox MB_YESNO|MB_ICONQUESTION "Also delete all AmCAT data on this PC (projects and documents)?$\r$\n$\r$\nChoose No to keep it; a new install of AmCAT will find it again. Backups in Documents\AmCAT backups are never deleted." /SD IDNO IDYES deldata IDNO keepdata
  deldata:
    IfFileExists "$WINDIR\Sysnative\wsl.exe" 0 +3
      nsExec::ExecToLog '"$WINDIR\Sysnative\wsl.exe" --terminate AmCAT'
      nsExec::ExecToLog '"$WINDIR\Sysnative\wsl.exe" --unregister AmCAT'
    RMDir /r "$LOCALAPPDATA\AmCAT"
    Goto done
  keepdata:
    IfFileExists "$WINDIR\Sysnative\wsl.exe" 0 +2
      nsExec::ExecToLog '"$WINDIR\Sysnative\wsl.exe" --terminate AmCAT'
  done:
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "AmCAT"
  SetShellVarContext current
  Delete "$SMPROGRAMS\AmCAT.lnk"
  Delete "$DESKTOP\AmCAT.lnk"
  RMDir /r "$INSTDIR\runtime"
  RMDir /r "$INSTDIR\app"
  RMDir /r "$INSTDIR\engine"
  Delete "$INSTDIR\AmCAT.exe"
  Delete "$INSTDIR\AmCAT.exe.config"
  Delete "$INSTDIR\Uninstall AmCAT.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTKEY}"
SectionEnd
