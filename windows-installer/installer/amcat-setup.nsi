; AmCAT setup (prototype). Per-user install, no administrator. Contains both routes:
; the simple route (runs directly on Windows) and the Linux engine for WSL (used only when chosen).
; Build: makensis -DVERSION=0.4.0 -DSTAGE=<folder with AmCAT.exe and engine/> amcat-setup.nsi
Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "nsDialogs.nsh"

!ifndef VERSION
  !define VERSION "0.4.0"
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
!define MUI_WELCOMEPAGE_TEXT "AmCAT is a tool for searching, analysing and annotating large collections of text.$\r$\n$\r$\nThis setup installs AmCAT for you only. You do not need to type any commands.$\r$\n$\r$\nOn the next page you choose how AmCAT runs on this PC. If you are not sure, keep the first choice: it needs no administrator rights and no restart. You can change it later in AmCAT under More...$\r$\n$\r$\nAmCAT needs about 1 GB of disk space plus room for your documents."
!define MUI_FINISHPAGE_RUN "$INSTDIR\AmCAT.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start AmCAT now"
!define MUI_FINISHPAGE_TEXT "AmCAT is installed. You find it in the Start menu.$\r$\n$\r$\nIt opens in your browser at http://localhost and keeps running in the tray (bottom right of the screen)."

Var RouteDlg
Var RbSimple
Var RbWsl
Var RbDocker
Var RbRancher
Var RbPodman
Var ChosenRoute

Function RoutePage
  !insertmacro MUI_HEADER_TEXT "How should AmCAT run?" "If you are not sure, keep the first choice. You can change it later in AmCAT under More..."
  nsDialogs::Create 1018
  Pop $RouteDlg
  ${If} $RouteDlg == error
    Abort
  ${EndIf}
  ${NSD_CreateRadioButton} 0 0u 100% 11u "&Simple (recommended): directly on Windows"
  Pop $RbSimple
  ${NSD_AddStyle} $RbSimple ${WS_GROUP}
  ${NSD_CreateLabel} 12u 11u 95% 18u "Nothing else to install. No administrator rights, no restart. Best for most people."
  Pop $0
  ${NSD_CreateLabel} 0 32u 100% 10u "Advanced, only if you need it:"
  Pop $0
  ${NSD_CreateRadioButton} 0 44u 100% 11u "&Linux engine (WSL): AmCAT's own Linux with Docker Engine"
  Pop $RbWsl
  ${NSD_CreateLabel} 12u 55u 95% 10u "Needs an administrator once and a restart. Needed later for the PostgreSQL version."
  Pop $0
  ${NSD_CreateRadioButton} 0 67u 100% 11u "&Docker Desktop (already installed)"
  Pop $RbDocker
  ${NSD_CreateLabel} 12u 78u 95% 10u "Free for personal use, education and small organisations; paid for large ones and government."
  Pop $0
  ${NSD_CreateRadioButton} 0 90u 100% 11u "&Rancher Desktop (already installed)"
  Pop $RbRancher
  ${NSD_CreateLabel} 12u 101u 95% 10u "Free and open source. Its container engine must be set to dockerd (moby)."
  Pop $0
  ${NSD_CreateRadioButton} 0 113u 100% 11u "&Podman Desktop (already installed)"
  Pop $RbPodman
  ${NSD_CreateLabel} 12u 124u 95% 10u "Free and open source. Compose must be set up in Podman Desktop."
  Pop $0
  ${If} $ChosenRoute == "wsl"
    ${NSD_Check} $RbWsl
  ${ElseIf} $ChosenRoute == "docker"
    ${NSD_Check} $RbDocker
  ${ElseIf} $ChosenRoute == "rancher"
    ${NSD_Check} $RbRancher
  ${ElseIf} $ChosenRoute == "podman"
    ${NSD_Check} $RbPodman
  ${Else}
    ${NSD_Check} $RbSimple
  ${EndIf}
  nsDialogs::Show
FunctionEnd

Function RoutePageLeave
  StrCpy $ChosenRoute "simple"
  ${NSD_GetState} $RbWsl $0
  ${If} $0 == ${BST_CHECKED}
    StrCpy $ChosenRoute "wsl"
  ${EndIf}
  ${NSD_GetState} $RbDocker $0
  ${If} $0 == ${BST_CHECKED}
    StrCpy $ChosenRoute "docker"
  ${EndIf}
  ${NSD_GetState} $RbRancher $0
  ${If} $0 == ${BST_CHECKED}
    StrCpy $ChosenRoute "rancher"
  ${EndIf}
  ${NSD_GetState} $RbPodman $0
  ${If} $0 == ${BST_CHECKED}
    StrCpy $ChosenRoute "podman"
  ${EndIf}
FunctionEnd

Function .onInit
  StrCpy $ChosenRoute "simple"
  IfFileExists "$LOCALAPPDATA\AmCAT\route.txt" 0 done
    FileOpen $0 "$LOCALAPPDATA\AmCAT\route.txt" r
    FileRead $0 $1
    FileClose $0
    ${If} $1 == "wsl"
      StrCpy $ChosenRoute "wsl"
    ${ElseIf} $1 == "docker"
      StrCpy $ChosenRoute "docker"
    ${ElseIf} $1 == "rancher"
      StrCpy $ChosenRoute "rancher"
    ${ElseIf} $1 == "podman"
      StrCpy $ChosenRoute "podman"
    ${EndIf}
  done:
FunctionEnd

!insertmacro MUI_PAGE_WELCOME
Page custom RoutePage RoutePageLeave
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
  CreateDirectory "$LOCALAPPDATA\AmCAT"
  FileOpen $0 "$LOCALAPPDATA\AmCAT\route.txt" w
  FileWrite $0 $ChosenRoute
  FileClose $0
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
    IfFileExists "$LOCALAPPDATA\AmCAT\docker\docker-compose.yml" 0 +3
      nsExec::ExecToLog 'cmd.exe /d /c podman compose -p amcat -f "$LOCALAPPDATA\AmCAT\docker\docker-compose.yml" --env-file "$LOCALAPPDATA\AmCAT\docker\.env" down -v'
      nsExec::ExecToLog 'cmd.exe /d /c docker compose -p amcat -f "$LOCALAPPDATA\AmCAT\docker\docker-compose.yml" --env-file "$LOCALAPPDATA\AmCAT\docker\.env" down -v'
    RMDir /r "$LOCALAPPDATA\AmCAT"
    Goto done
  keepdata:
    IfFileExists "$LOCALAPPDATA\AmCAT\docker\docker-compose.yml" 0 +3
      nsExec::ExecToLog 'cmd.exe /d /c podman compose -p amcat -f "$LOCALAPPDATA\AmCAT\docker\docker-compose.yml" --env-file "$LOCALAPPDATA\AmCAT\docker\.env" down'
      nsExec::ExecToLog 'cmd.exe /d /c docker compose -p amcat -f "$LOCALAPPDATA\AmCAT\docker\docker-compose.yml" --env-file "$LOCALAPPDATA\AmCAT\docker\.env" down'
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
