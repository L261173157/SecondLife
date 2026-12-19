Unicode true
!include MUI2.nsh
!include x64.nsh
Name "清溪渡口"
OutFile "${OUT}/SecondLife-Setup-x64.exe"
InstallDir "$LOCALAPPDATA\Programs\SecondLife"
RequestExecutionLevel user
SetCompressor zlib
!define Key "Software\Microsoft\Windows\CurrentVersion\Uninstall\SecondLifeQingxi"
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "需要 64 位 Windows。"
    Abort
  ${EndIf}
FunctionEnd

Section
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  File /r "${OUT}/windows/*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\清溪渡口.lnk" "$INSTDIR\SecondLife.exe"
  WriteRegStr HKCU "${Key}" "DisplayName" "清溪渡口 · SecondLife"
  WriteRegStr HKCU "${Key}" "DisplayVersion" "0.4.1"
  WriteRegStr HKCU "${Key}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${Key}" "DisplayIcon" "$INSTDIR\SecondLife.exe"
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  !include "${OUT}/remove-files.nsh"
  Delete "$SMPROGRAMS\清溪渡口.lnk"
  DeleteRegKey HKCU "${Key}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
