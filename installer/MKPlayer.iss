; MK Player installer (formerly NEXUS Player). Per-user install, no admin rights.
#define AppName "MK Player"
#define AppVersion "2.3.0"
#define Exe "MKPlayer.exe"
#define ProgId "MKPlayer.Video"
#define LegacyProgId "NEXUSPlayer.Video"

[Setup]
AppId=MKPlayer
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Minh Khôi
AppComments=Your Cinema. Your Way.
DefaultDirName={localappdata}\Programs\MK Player
DefaultGroupName={#AppName}
VersionInfoVersion=2.3.0.0
VersionInfoProductName={#AppName}
VersionInfoCompany=Minh Khôi
VersionInfoDescription=MK Player — Your Cinema. Your Way.
CloseApplications=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist\installer
OutputBaseFilename=MKPlayer-Setup
SetupIconFile=..\assets\MKPlayer.ico
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#Exe}
Compression=lzma2
SolidCompression=yes
ChangesAssociations=yes
WizardStyle=modern

[Files]
Source: "..\dist\portable\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Run]
; Also runs after a silent in-app update (no skipifsilent), so MK Player reopens on its own.
Filename: "{app}\{#Exe}"; Description: "Mở MK Player"; Flags: nowait postinstall

[Tasks]
Name: "desktopicon"; Description: "Tạo lối tắt MK Player trên màn hình nền"; Flags: unchecked

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#Exe}"; Comment: "Your Cinema. Your Way."
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#Exe}"; Tasks: desktopicon
Name: "{autoprograms}\{#AppName} - Ứng dụng mặc định"; Filename: "{win}\explorer.exe"; Parameters: "ms-settings:defaultapps"

[InstallDelete]
; Old NEXUS Player shortcuts (the old program folder is removed by its own uninstaller, see [Code]).
Type: files; Name: "{autoprograms}\NEXUS Player.lnk"
Type: files; Name: "{autoprograms}\NEXUS Player - Ứng dụng mặc định.lnk"
Type: files; Name: "{autodesktop}\NEXUS Player.lnk"

[Registry]
; Default Apps / Open With registration under the new identity.
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#AppName}"; ValueData: "Software\MKPlayer\Capabilities"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\MKPlayer\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#AppName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\MKPlayer\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "MK Player — Your Cinema. Your Way. Trình phát video ngoại tuyến."
Root: HKCU; Subkey: "Software\MKPlayer\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\{#Exe},0"
Root: HKCU; Subkey: "Software\Classes\{#ProgId}"; ValueType: string; ValueData: "Video MK Player"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\{#ProgId}\DefaultIcon"; ValueType: string; ValueData: "{app}\{#Exe},0"
Root: HKCU; Subkey: "Software\Classes\{#ProgId}\shell\open\command"; ValueType: string; ValueData: """{app}\{#Exe}"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\Applications\{#Exe}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#AppName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#Exe}\shell\open\command"; ValueType: string; ValueData: """{app}\{#Exe}"" ""%1"""
; Compatibility: a user who had chosen NEXUS Player as default keeps a working default.
; Windows UserChoice still points at the old ProgId; it now launches MK Player. UserChoice itself is never modified.
Root: HKCU; Subkey: "Software\Classes\{#LegacyProgId}"; ValueType: string; ValueData: "Video MK Player"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\{#LegacyProgId}\DefaultIcon"; ValueType: string; ValueData: "{app}\{#Exe},0"
Root: HKCU; Subkey: "Software\Classes\{#LegacyProgId}\shell\open\command"; ValueType: string; ValueData: """{app}\{#Exe}"" ""%1"""
; Retire leftover NEXUS Player registration if its uninstaller is missing.
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueName: "NEXUS Player"; ValueType: none; Flags: deletevalue
Root: HKCU; Subkey: "Software\NEXUSPlayer"; ValueType: none; Flags: deletekey
#define Assoc(Ext)   "Root: HKCU; Subkey: ""Software\MKPlayer\Capabilities\FileAssociations""; ValueType: string; ValueName: """ + Ext + """; ValueData: """ + ProgId + """" + NewLine +   "Root: HKCU; Subkey: ""Software\Classes\" + Ext + "\OpenWithProgids""; ValueType: string; ValueName: """ + ProgId + """; ValueData: """"; Flags: uninsdeletevalue" + NewLine +   "Root: HKCU; Subkey: ""Software\Classes\" + Ext + "\OpenWithProgids""; ValueName: """ + LegacyProgId + """; ValueType: none; Flags: deletevalue" + NewLine +   "Root: HKCU; Subkey: ""Software\Classes\Applications\" + Exe + "\SupportedTypes""; ValueType: string; ValueName: """ + Ext + """; ValueData: """""
#emit Assoc(".mkv")
#emit Assoc(".mp4")
#emit Assoc(".avi")
#emit Assoc(".mov")
#emit Assoc(".webm")
#emit Assoc(".m4v")
#emit Assoc(".mpeg")
#emit Assoc(".mpg")

[Code]
const
  LegacyKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\NEXUSPlayer_is1';

{ Silently remove an installed NEXUS Player before installing MK Player.
  Its uninstaller keeps %LOCALAPPDATA%\NEXUSPlayer (watch history); MK Player migrates that folder on first launch. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  Uninstaller: String;
  Code: Integer;
begin
  if (CurStep = ssInstall) and RegQueryStringValue(HKCU, LegacyKey, 'UninstallString', Uninstaller) then
  begin
    Uninstaller := RemoveQuotes(Uninstaller);
    if FileExists(Uninstaller) then
      Exec(Uninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, Code);
  end;
end;
