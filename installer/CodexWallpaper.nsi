Unicode true
RequestExecutionLevel user
SetCompressor /SOLID lzma

!include "MUI2.nsh"

!ifndef PUBLISH_DIR
  !error "PUBLISH_DIR is required"
!endif
!ifndef OUTPUT_DIR
  !error "OUTPUT_DIR is required"
!endif

!define APP_NAME "Codex Wallpaper"
!define APP_EXE "CodexWallpaper.exe"
!define APP_VERSION "0.2.0"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\CodexWallpaper"

Name "${APP_NAME}"
OutFile "${OUTPUT_DIR}\CodexWallpaper-Setup-${APP_VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\CodexWallpaper"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"

!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "启动 Codex Wallpaper"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Function .onInit
  SetShellVarContext current
  SetRegView 64
  Call CheckDotNetDesktopRuntime
FunctionEnd

Function un.onInit
  SetShellVarContext current
  SetRegView 64
FunctionEnd

Function CheckDotNetDesktopRuntime
  StrCpy $0 0
runtime_loop:
  ClearErrors
  EnumRegValue $1 HKLM "SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App" $0
  IfErrors runtime_missing
  StrCpy $2 $1 2
  StrCmp $2 "8." runtime_found
  IntOp $0 $0 + 1
  Goto runtime_loop

runtime_missing:
  MessageBox MB_YESNO|MB_ICONEXCLAMATION "Codex Wallpaper 需要 Microsoft .NET 8 Desktop Runtime (x64)。是否打开官方下载页面？" IDYES runtime_download IDNO runtime_abort
runtime_download:
  ExecShell "open" "https://dotnet.microsoft.com/en-us/download/dotnet/8.0/runtime"
runtime_abort:
  Abort
runtime_found:
FunctionEnd

Section "安装" SecInstall
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  IfFileExists "$INSTDIR\${APP_EXE}" 0 install_files
    ExecWait '$\"$INSTDIR\${APP_EXE}$\" --shutdown'
    Sleep 1000
install_files:
  File /oname=${APP_EXE} "${PUBLISH_DIR}\${APP_EXE}"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateDirectory "$SMPROGRAMS\Codex Wallpaper"
  CreateShortcut "$SMPROGRAMS\Codex Wallpaper\Codex Wallpaper.lnk" "$INSTDIR\${APP_EXE}"
  CreateShortcut "$SMPROGRAMS\Codex Wallpaper\卸载 Codex Wallpaper.lnk" "$INSTDIR\Uninstall.exe"

  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "Codex Wallpaper"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  IfFileExists "$INSTDIR\${APP_EXE}" 0 +2
    ExecWait '$\"$INSTDIR\${APP_EXE}$\" --shutdown'
  Sleep 1000

  Delete "$INSTDIR\${APP_EXE}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Codex Wallpaper\Codex Wallpaper.lnk"
  Delete "$SMPROGRAMS\Codex Wallpaper\卸载 Codex Wallpaper.lnk"
  RMDir "$SMPROGRAMS\Codex Wallpaper"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "CodexWallpaper"
SectionEnd
