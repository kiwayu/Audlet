; Inno Setup script. tools\publish.ps1 runs this after publishing.
; AppName and AppId can be set with /D to build a copy that installs beside the released one under names of its own.
#ifndef AppName
#define AppName "Audlet"
#endif
#ifndef AppId
#define AppId "{{7C1B4C6E-3B0A-4F0B-9B7B-3F2A6E8D1A11}"
#endif
#ifndef AppVersion
#define AppVersion "1.0.0"
#endif
#define AppExe "Audlet.exe"
#define AppPublisher "kiwayu"
#define AppUrl "https://github.com/kiwayu/Audlet"
#define SourceDir "..\dist\Audlet"
#define ProgId StringChange(AppName, " ", "") + ".AudioFile.1"
#define Capabilities "Software\" + AppName + "\Capabilities"
; The audio types Audlet reads, as listed in Audlet.Core\Library\AudioExtensions.cs; a unit test keeps the two the same.
#dim AudioTypes[10] {".mp3", ".m4a", ".m4b", ".aac", ".ogg", ".opus", ".flac", ".wav", ".wv", ".wma"}

[Setup]
AppId={#AppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}
; The text fields, as the number fields refuse a pre-release version such as 1.3.0-beta.1.
VersionInfoTextVersion={#AppVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} Setup
; The app targets Windows 10 version 2004 (build 19041) and later.
MinVersion=10.0.19041
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
OutputDir=..\dist
OutputBaseFilename=Audlet-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
WizardStyle=modern
SetupIconFile=..\Audlet\app.ico
; Tells Explorer the file types changed, after installing and after uninstalling.
ChangesAssociations=yes

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

; Audlet joins Explorer's Open with list and the Default apps page for each audio type, for this user only. It never makes
; itself the default: it adds its own ProgID to each type's OpenWithProgids and leaves the type's own value alone.
; Uninstalling takes away each value and key it added; a type's key goes only if nothing else is left in it.
#define i
#sub RegisterType
Root: HKCU; Subkey: "Software\Classes\{#AudioTypes[i]}"; Flags: uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Classes\{#AudioTypes[i]}\OpenWithProgids"; Flags: uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Classes\{#AudioTypes[i]}\OpenWithProgids"; ValueType: string; ValueName: "{#ProgId}"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "{#Capabilities}\FileAssociations"; ValueType: string; ValueName: "{#AudioTypes[i]}"; ValueData: "{#ProgId}"
#endsub

[Registry]
Root: HKCU; Subkey: "Software\Classes\{#ProgId}"; ValueType: string; ValueName: ""; ValueData: "Audio file"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\{#ProgId}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"
Root: HKCU; Subkey: "Software\Classes\{#ProgId}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""
Root: HKCU; Subkey: "Software\{#AppName}"; Flags: uninsdeletekeyifempty
Root: HKCU; Subkey: "{#Capabilities}"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#AppName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "{#Capabilities}"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Audiobook player that keeps your place in every book"
#for {i = 0; i < DimOf(AudioTypes); i++} RegisterType
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#AppName}"; ValueData: "{#Capabilities}"; Flags: uninsdeletevalue
; Start with Windows is Audlet's own to turn on, under the app's name. Uninstalling takes its entry away, and the state
; Task Manager keeps for it, without adding either at install.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: dontcreatekey uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start {#AppName}"; Flags: nowait postinstall skipifsilent
