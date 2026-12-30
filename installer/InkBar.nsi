Unicode true
ManifestDPIAware true
RequestExecutionLevel user
SetCompressor /SOLID zlib
SetDatablockOptimize on
!include "MUI2.nsh"
!include "WinVer.nsh"
!define PRODUCT "墨窗"
!define VER "4.10"
!define SOURCE "..\outputs\InkBar410.exe"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\InkBar"
!define EXE "$INSTDIR\墨窗.exe"
Name "${PRODUCT} ${VER}"
OutFile "..\outputs\墨窗-4.10-安装包.exe"
InstallDir "$LOCALAPPDATA\Programs\InkBar"
BrandingText "墨窗    /    4.10"
VIProductVersion "4.10.0.0"
VIAddVersionKey /LANG=2052 "ProductName" "墨窗"
VIAddVersionKey /LANG=2052 "FileDescription" "墨窗 4.10 安装程序"
VIAddVersionKey /LANG=2052 "FileVersion" "4.10.0.0"
VIAddVersionKey /LANG=2052 "ProductVersion" "4.10.0.0"
VIAddVersionKey /LANG=2052 "LegalCopyright" "墨窗"
!define MUI_ICON "..\src\InkBar.ico"
!define MUI_UNICON "..\src\InkBar.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "sidebar.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "sidebar.bmp"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "安装墨窗 4.10"
!define MUI_WELCOMEPAGE_TEXT "在一张简洁的工作表里查看自选股、分时和市场行情。$\r$\n$\r$\n安装仅对当前 Windows 用户生效。可独立添加自选股和分组，或读取本机的东方财富、同花顺自选库。联网行情由你自行开启。$\r$\n$\r$\n安装位置$\r$\n$INSTDIR"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "墨窗已安装"
!define MUI_FINISHPAGE_TEXT "从开始菜单打开「墨窗」即可使用。$\r$\n$\r$\n点击「我的自选」中的「＋ 管理」添加股票或新建分组。也可通过「自选来源」切换到东方财富或同花顺。"
!define MUI_FINISHPAGE_RUN "${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "启动墨窗"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\快速指南.txt"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "查看快速指南"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Function .onInit
    SetShellVarContext current
    ${IfNot} ${AtLeastWin10}
        MessageBox MB_ICONSTOP|MB_OK "墨窗需要 Windows 10 或更高版本。" /SD IDOK
        Abort
    ${EndIf}
    ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
    ${If} $0 < 528040
        MessageBox MB_ICONSTOP|MB_OK "请先安装微软 .NET Framework 4.8 或更高版本，或通过 Windows 更新完成安装。" /SD IDOK
        Abort
    ${EndIf}
    ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
    ${If} $0 != ""
    ${AndIf} $0 != $INSTDIR
        MessageBox MB_ICONSTOP|MB_OK "已在其他位置安装墨窗，请先卸载原版本。" /SD IDOK
        Abort
    ${EndIf}
    ${If} $0 == ""
    ${AndIf} ${FileExists} "$INSTDIR\*.*"
        MessageBox MB_ICONSTOP|MB_OK "安装目录中已有其他文件。请先检查该目录，避免覆盖原有内容。$\r$\n$INSTDIR" /SD IDOK
        Abort
    ${EndIf}
FunctionEnd

!macro CheckClosed
    ${If} ${FileExists} "${EXE}"
      retry:
        ClearErrors
        FileOpen $1 "${EXE}" a
        ${If} ${Errors}
            MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "请先在系统托盘右键点击墨窗并选择「退出墨窗」，然后重试。" /SD IDCANCEL IDRETRY retry
            Abort
        ${EndIf}
        FileClose $1
    ${EndIf}
!macroend

Section "墨窗"
    !insertmacro CheckClosed
    SetOutPath "$INSTDIR"
    AllowSkipFiles off
    SetOverwrite on
    File /oname=墨窗.exe "${SOURCE}"
    File "快速指南.txt"
    File "..\LICENSE"
    File "..\THIRD_PARTY_NOTICES.md"
    WriteUninstaller "$INSTDIR\卸载墨窗.exe"
    CreateDirectory "$SMPROGRAMS\墨窗"
    CreateShortcut "$SMPROGRAMS\墨窗\墨窗.lnk" "${EXE}"
    CreateShortcut "$SMPROGRAMS\墨窗\快速指南.lnk" "$INSTDIR\快速指南.txt"
    ${IfNot} ${FileExists} "$DESKTOP\墨窗.exe"
    ${AndIfNot} ${FileExists} "$DESKTOP\墨窗.lnk"
        ClearErrors
        CreateShortcut "$DESKTOP\墨窗.lnk" "${EXE}"
        ${IfNot} ${Errors}
            WriteRegDWORD HKCU "${ARP}" "DesktopLink" 1
        ${EndIf}
    ${EndIf}
    WriteRegStr HKCU "${ARP}" "DisplayName" "墨窗"
    WriteRegStr HKCU "${ARP}" "DisplayVersion" "4.10.0"
    WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${ARP}" "DisplayIcon" "${EXE},0"
    WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\卸载墨窗.exe"'
    WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"$INSTDIR\卸载墨窗.exe" /S'
    WriteRegDWORD HKCU "${ARP}" "NoModify" 1
    WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
    SectionGetSize 0 $0
    IntOp $0 $0 + 100
    WriteRegDWORD HKCU "${ARP}" "EstimatedSize" $0
SectionEnd

Function un.onInit
    SetShellVarContext current
    ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
    ${If} $0 != $INSTDIR
        MessageBox MB_ICONSTOP|MB_OK "未找到匹配的墨窗安装记录。" /SD IDOK
        Abort
    ${EndIf}
FunctionEnd

Section "Uninstall"
    !insertmacro CheckClosed
    ClearErrors
    Delete "${EXE}"
    ${If} ${Errors}
        MessageBox MB_ICONSTOP|MB_OK "无法移除墨窗，请退出程序后重试。" /SD IDOK
        Abort
    ${EndIf}
    ReadRegDWORD $0 HKCU "${ARP}" "DesktopLink"
    ${If} $0 == 1
        Delete "$DESKTOP\墨窗.lnk"
    ${EndIf}
    Delete "$SMPROGRAMS\墨窗\墨窗.lnk"
    Delete "$SMPROGRAMS\墨窗\快速指南.lnk"
    RMDir "$SMPROGRAMS\墨窗"
    Delete "$INSTDIR\快速指南.txt"
    Delete "$INSTDIR\LICENSE"
    Delete "$INSTDIR\THIRD_PARTY_NOTICES.md"
    Delete "$INSTDIR\卸载墨窗.exe"
    DeleteRegKey HKCU "${ARP}"
    RMDir "$INSTDIR"
SectionEnd
