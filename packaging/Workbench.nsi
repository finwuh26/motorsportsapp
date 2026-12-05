Unicode True
!include "MUI2.nsh"
!include "x64.nsh"

!ifndef VERSION
    !error "Pass VERSION from Directory.Build.props"
!endif
!ifndef INPUT
    !define INPUT "artifacts/portable"
!endif
!ifndef OUTPUT
    !define OUTPUT "artifacts/MotorsportsWorkbench-Setup-${VERSION}-win-x64.exe"
!endif

!define PRODUCT_NAME "Motorsports Workbench"
Name "${PRODUCT_NAME}"
BrandingText "${PRODUCT_NAME} ${VERSION}"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\${PRODUCT_NAME}"
InstallDirRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MotorsportsWorkbench" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetDateSave off
ManifestDPIAware true
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1033 "ProductName" "${PRODUCT_NAME}"
VIAddVersionKey /LANG=1033 "FileDescription" "Per-user Windows installer"
VIAddVersionKey /LANG=1033 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "LegalCopyright" "MotorsportsApp Contributors"
!define APP_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\MotorsportsWorkbench"
!define MUI_ICON "src/MotorsportsApp.Desktop/Assets/Workbench.ico"
!define MUI_UNICON "src/MotorsportsApp.Desktop/Assets/Workbench.ico"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\MotorsportsWorkbench.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
    ${IfNot} ${IsNativeAMD64}
        MessageBox MB_ICONSTOP "Motorsports Workbench requires Windows x64." /SD IDOK
        Abort
    ${EndIf}
FunctionEnd

Section "Install"
    SetShellVarContext current
    SetOutPath "$INSTDIR"
    ClearErrors
    File "${INPUT}/MotorsportsWorkbench.exe"
    IfErrors 0 +3
        MessageBox MB_ICONSTOP "The program could not be replaced. Close Motorsports Workbench and retry." /SD IDOK
        Abort
    File "${INPUT}/LICENSE.txt"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    CreateShortCut "$SMPROGRAMS\${PRODUCT_NAME}.lnk" "$INSTDIR\MotorsportsWorkbench.exe"
    WriteRegStr HKCU "${APP_KEY}" "DisplayName" "${PRODUCT_NAME}"
    WriteRegStr HKCU "${APP_KEY}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${APP_KEY}" "DisplayIcon" "$INSTDIR\MotorsportsWorkbench.exe"
    WriteRegStr HKCU "${APP_KEY}" "Publisher" "MotorsportsApp Contributors"
    WriteRegStr HKCU "${APP_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${APP_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "${APP_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD HKCU "${APP_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${APP_KEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
    SetShellVarContext current
    ClearErrors
    Delete "$INSTDIR\MotorsportsWorkbench.exe"
    IfErrors 0 +3
        MessageBox MB_ICONSTOP "Close Motorsports Workbench, then run uninstall again." /SD IDOK
        Abort
    Delete "$INSTDIR\LICENSE.txt"
    Delete "$INSTDIR\Uninstall.exe"
    Delete "$SMPROGRAMS\${PRODUCT_NAME}.lnk"
    DeleteRegKey HKCU "${APP_KEY}"
    RMDir "$INSTDIR"
SectionEnd
