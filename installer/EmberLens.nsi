; NSIS 3 Unicode. VERSION, APPDIR and OUTPUT come from scripts/installer.cjs.
Unicode True
ManifestDPIAware True
ManifestSupportedOS all
RequestExecutionLevel user
CRCCheck force
SetCompressor /SOLID lzma
SetCompressorDictSize 16
!include MUI2.nsh
!include LogicLib.nsh
!include FileFunc.nsh
!include WinVer.nsh
!include x64.nsh
!include Win\COM.nsh

!define PRODUCT "焰镜"
!define HOME "https://tavern.fanapi.cc/ember/"
!define APPKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\EmberLens"
!define EXE "EmberLens.exe"
!define MARKER "EmberLens.install"
!define UNINSTALLER "Uninstall.exe"
Name "${PRODUCT}"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\EmberLens"
InstallDirRegKey HKCU "${APPKEY}" "InstallLocation"
BrandingText "焰镜  ·  v${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "焰镜 EmberLens"
VIAddVersionKey "FileDescription" "焰镜 Windows x64 安装程序"
VIAddVersionKey "LegalCopyright" "Copyright (c) 2026 Fansky123 and EmberLens contributors"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "CompanyName" "EmberLens contributors"

!define MUI_ICON "..\Ember\ember.ico"
!define MUI_UNICON "..\Ember\ember.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "welcome.bmp"
!define MUI_WELCOMEFINISHPAGE_BITMAP_STRETCH FitControl
!define MUI_WELCOMEPAGE_TITLE "欢迎安装焰镜"
!define MUI_WELCOMEPAGE_TEXT "《火炬之光：无限》的 Windows 桌面助手。$\r$\n$\r$\n将为当前用户安装焰镜和运行时，并在开始菜单中创建快捷方式。无需管理员权限。$\r$\n$\r$\n如果正在使用焰镜，请先右键托盘图标，选择「退出焰镜」。升级会保留设置、行情和刷图记录。"
!define MUI_DIRECTORYPAGE_TEXT_TOP "请选择空文件夹。已有安装版请使用原安装目录。个人设置和刷图记录会单独保存在当前用户的数据目录中。"
!define MUI_ABORTWARNING
!insertmacro MUI_PAGE_WELCOME
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE CheckDirectory
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "焰镜已安装"
!define MUI_FINISHPAGE_TEXT "你可以从开始菜单打开焰镜。$\r$\n$\r$\n首次使用时，在游戏设置中开启本地日志，然后进入角色。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "启动焰镜"
!define MUI_FINISHPAGE_SHOWREADME
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION AddDesktop
!define MUI_FINISHPAGE_SHOWREADME_TEXT "创建桌面快捷方式"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!insertmacro MUI_PAGE_FINISH
!define MUI_UNCONFIRMPAGE_TEXT_TOP "将删除焰镜及其安装的快捷方式。个人设置、历史行情和刷图记录将保留。请先从系统托盘退出焰镜。"
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Var Known
Var Stage
Var Lock

!macro Init
  SetShellVarContext current
  SetRegView 64
  System::Call 'kernel32::CreateMutexW(p 0, i 0, w "Local\EmberLens.Setup.1") p.r0'
  StrCpy $Lock $0
  System::Call 'kernel32::WaitForSingleObject(p r0, i 1500) i.r1'
  ${If} $1 != 0
  ${AndIf} $1 != 128
    MessageBox MB_OK|MB_ICONSTOP "已有焰镜安装或卸载程序正在运行。" /SD IDOK
    SetErrorLevel 1618
    Abort
  ${EndIf}
  ReadRegStr $Known HKCU "${APPKEY}" "InstallLocation"
!macroend

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "焰镜需要 Windows 10 或 11 的 64 位版本。" /SD IDOK
    Abort
  ${EndIf}
  !insertmacro Init
FunctionEnd

; Only accept a fresh empty folder or this user's registered installation.
; Never unpack into the portable folder or an existing game directory.
Function CheckDirectory
  StrCmp $INSTDIR "" occupied
  StrCmp $INSTDIR "$LOCALAPPDATA\EmberLens" occupied
  StrCmp $Known "" fresh
  StrCmp $Known $INSTDIR 0 wrong
  ReadINIStr $0 "$INSTDIR\${MARKER}" "EmberLens" "Product"
  StrCmp $0 "EmberLens.Desktop" 0 occupied
  IfFileExists "$INSTDIR\${UNINSTALLER}" done occupied
  fresh:
    FindFirst $0 $1 "$INSTDIR\*"
    loop:
      StrCmp $1 "" empty
      StrCmp $1 "." more
      StrCmp $1 ".." more
      FindClose $0
      Goto occupied
    more:
      FindNext $0 $1
      Goto loop
    empty:
      FindClose $0
      Goto done
  wrong:
    MessageBox MB_OK|MB_ICONSTOP "已安装焰镜。请使用原目录 $Known ，更换安装目录前请先卸载旧版。" /SD IDOK
    SetErrorLevel 1638
    Abort
  occupied:
    MessageBox MB_OK|MB_ICONSTOP "这个目录已有其他文件。请选择空文件夹，请勿选择游戏或免安装版所在目录。" /SD IDOK
    SetErrorLevel 183
    Abort
  done:
    SetErrorLevel 0
FunctionEnd

!macro RequireClosed
  ${If} ${FileExists} "$INSTDIR\${EXE}"
    retryLock:
    StrCpy $1 12
    tryOpen:
    System::Call 'kernel32::CreateFileW(w "$INSTDIR\${EXE}",i 0x40000000,i 1,p 0,i 3,i 0,p 0) p.r0'
    ${If} $0 P= -1
      IntOp $1 $1 - 1
      ${If} $1 > 0
        Sleep 150
        Goto tryOpen
      ${EndIf}
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "焰镜正在使用中或文件不可写。请右键系统托盘中的焰镜图标，选择「退出焰镜」，然后重试。" /SD IDCANCEL IDRETRY retryLock
      SetErrorLevel 32
      Abort
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
  ${EndIf}
!macroend

; These are the only files the installer owns. Stage the entire payload
; before touching any old file. Each completed swap is independently reversible.
!macro Replace name
  IfFileExists "$INSTDIR\${name}" 0 +3
    Rename "$INSTDIR\${name}" "$Stage\${name}.previous"
    IfErrors rollback
  Rename "$Stage\${name}" "$INSTDIR\${name}"
  IfErrors rollback
!macroend
!macro Revert name
  IfFileExists "$Stage\${name}" +2 0
    Delete "$INSTDIR\${name}"
  IfFileExists "$Stage\${name}.previous" 0 +2
    Rename "$Stage\${name}.previous" "$INSTDIR\${name}"
!macroend
!macro Cleanup name
  Delete "$Stage\${name}"
  Delete "$Stage\${name}.previous"
!macroend
!macro Payload action
  !insertmacro ${action} "${EXE}"
  !insertmacro ${action} "LICENSE"
  !insertmacro ${action} "NOTICE.txt"
  !insertmacro ${action} "README.md"
  !insertmacro ${action} "${UNINSTALLER}"
  !insertmacro ${action} "${MARKER}"
!macroend

Function AddDesktop
  IfFileExists "$DESKTOP\焰镜.lnk" done
  SetOutPath "$INSTDIR"
  ClearErrors
  CreateShortcut "$DESKTOP\焰镜.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}"
  IfErrors done
  WriteRegDWORD HKCU "${APPKEY}" "DesktopShortcut" 1
  done:
FunctionEnd

Section "焰镜"
  Call CheckDirectory
  !insertmacro RequireClosed
  ClearErrors
  CreateDirectory "$INSTDIR"
  IfErrors unavailable
  GetTempFileName $Stage "$INSTDIR"
  IfErrors unavailable
  Delete "$Stage"
  CreateDirectory "$Stage"
  IfErrors unavailable
  SetOutPath "$Stage"
  SetOverwrite on
  ClearErrors
  File "${APPDIR}\${EXE}"
  File "${APPDIR}\LICENSE"
  File "${APPDIR}\NOTICE.txt"
  File "${APPDIR}\README.md"
  WriteUninstaller "$Stage\${UNINSTALLER}"
  ; Keep the marker ASCII even when the chosen path uses another code page.
  WriteINIStr "$Stage\${MARKER}" "EmberLens" "Product" "EmberLens.Desktop"
  SetOutPath "$INSTDIR"
  IfErrors fail
  !insertmacro Payload Replace
  ClearErrors
  WriteRegStr HKCU "${APPKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${APPKEY}" "DisplayName" "${PRODUCT}"
  WriteRegStr HKCU "${APPKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${APPKEY}" "Publisher" "EmberLens contributors"
  WriteRegStr HKCU "${APPKEY}" "DisplayIcon" "$INSTDIR\${EXE},0"
  WriteRegStr HKCU "${APPKEY}" "URLInfoAbout" "${HOME}"
  WriteRegStr HKCU "${APPKEY}" "UninstallString" '"$INSTDIR\${UNINSTALLER}"'
  WriteRegStr HKCU "${APPKEY}" "QuietUninstallString" '"$INSTDIR\${UNINSTALLER}" /S'
  WriteRegDWORD HKCU "${APPKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${APPKEY}" "NoRepair" 1
  IfErrors registryFailed
  !insertmacro Payload Cleanup
  RMDir "$Stage"
  ${GetSize} "$INSTDIR" "/S=0K /G=0" $0 $1 $2
  WriteRegDWORD HKCU "${APPKEY}" "EstimatedSize" $0
  IfFileExists "$SMPROGRAMS\焰镜.lnk" skipMenu
  ClearErrors
  CreateShortcut "$SMPROGRAMS\焰镜.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}"
  IfErrors skipMenu
  WriteRegDWORD HKCU "${APPKEY}" "StartShortcut" 1
  skipMenu:
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/DESKTOP" $1
  IfErrors done
  Call AddDesktop
  Goto done
  registryFailed:
    StrCmp $Known "" 0 rollback
    DeleteRegKey HKCU "${APPKEY}"
  rollback:
    !insertmacro Payload Revert
    ; If a file could not be restored, leave its backup in place.
    Goto failedCleanup
  fail:
    !insertmacro Payload Cleanup
  failedCleanup:
    Delete "$Stage\${EXE}"
    Delete "$Stage\LICENSE"
    Delete "$Stage\README.md"
    Delete "$Stage\NOTICE.txt"
    Delete "$Stage\${UNINSTALLER}"
    Delete "$Stage\${MARKER}"
    RMDir "$Stage"
  unavailable:
    MessageBox MB_OK|MB_ICONSTOP "安装未完成。请检查安装目录的写入权限、剩余空间，并确认已退出焰镜。" /SD IDOK
    SetErrorLevel 1603
    Abort
  done:
SectionEnd

Function un.onInit
  !insertmacro Init
  StrCmp $Known "" wrong
  StrCmp $Known $INSTDIR 0 wrong
  ReadINIStr $0 "$INSTDIR\${MARKER}" "EmberLens" "Product"
  StrCmp $0 "EmberLens.Desktop" done
  wrong:
    MessageBox MB_OK|MB_ICONSTOP "无法核对焰镜的安装目录，未删除任何文件。" /SD IDOK
    Abort
  done:
FunctionEnd

; Leave replacement shortcuts alone if the user changed their target.
Function un.RemoveLink
  Pop $4
  IfFileExists "$4" 0 done
  !insertmacro ComHlpr_CreateInProcInstance ${CLSID_ShellLink} ${IID_IShellLink} r0 ""
  ${If} $0 P<> 0
    ${IUnknown::QueryInterface} $0 '("${IID_IPersistFile}",.r1)'
    ${If} $1 P<> 0
      ${IPersistFile::Load} $1 '("$4",0).r2'
      ${If} $2 = 0
        ${IShellLink::GetPath} $0 '(.r3,${NSIS_MAX_STRLEN},0,4).r2'
        ${If} $2 = 0
        ${AndIf} $3 == "$INSTDIR\${EXE}"
          Delete "$4"
        ${EndIf}
      ${EndIf}
      ${IUnknown::Release} $1 ""
    ${EndIf}
    ${IUnknown::Release} $0 ""
  ${EndIf}
  done:
FunctionEnd

Section "Uninstall"
  !insertmacro RequireClosed
  ClearErrors
  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\NOTICE.txt"
  Delete "$INSTDIR\README.md"
  IfErrors busy
  ReadRegDWORD $0 HKCU "${APPKEY}" "DesktopShortcut"
  ${If} $0 = 1
    Push "$DESKTOP\焰镜.lnk"
    Call un.RemoveLink
  ${EndIf}
  ReadRegDWORD $0 HKCU "${APPKEY}" "StartShortcut"
  ${If} $0 = 1
    Push "$SMPROGRAMS\焰镜.lnk"
    Call un.RemoveLink
  ${EndIf}
  DeleteRegKey HKCU "${APPKEY}"
  Delete "$INSTDIR\${MARKER}"
  Delete "$INSTDIR\${UNINSTALLER}"
  RMDir "$INSTDIR"
  Goto done
  busy:
    MessageBox MB_OK|MB_ICONSTOP "仍有文件正在使用。请关闭焰镜和已打开的说明文件后重试。" /SD IDOK
    Abort
  done:
SectionEnd
