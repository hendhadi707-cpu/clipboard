; Compile this script with Inno Setup 5.6.1 (Unicode) to support Windows XP SP3 through Windows 11.
; (Inno Setup 6 dropped Windows XP/Vista support.)

#define MyAppName "CLIPBOARD MANAGER"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "CLIPBOARD MANAGER"
#define MyAppExeName "ClipboardManager.exe"

[Setup]
AppId={{8F9F4E2D-52A1-4B3D-9F66-19E2D73F9012}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={pf}\ClipboardManager
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
OutputDir=..\publish\installer
OutputBaseFilename=ClipboardManager-XPTo11-Setup
Compression=lzma2/ultra64
SolidCompression=yes
MinVersion=0,5.01.2600sp3
PrivilegesRequired=lowest

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "Run automatically when Windows starts"; GroupDescription: "Startup"; Flags: checkedonce

[Files]
Source: "..\publish\win-xp-to-11\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{commondesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "ClipboardManager"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
function IsDotNet4Installed(): Boolean;
var
  installVal: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Install', installVal) and (installVal = 1);
  if not Result then
    Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Client', 'Install', installVal) and (installVal = 1);
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  if not IsDotNet4Installed() then
  begin
    if MsgBox('Microsoft .NET Framework 4.0 is required on Windows XP / Windows 7.' + #13#10 +
              'Please install dotNetFx40_Full_x86_x64.exe first, then re-run this installer.' + #13#10 + #13#10 +
              'Continue installation anyway?', mbConfirmation, MB_YESNO) = IDNO then
    begin
      Result := False;
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: string;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\ClipboardManager');
    if DirExists(DataDir) then
    begin
      if MsgBox('Do you want to DELETE all saved clipboard history, SQLite database, and stored images?' + #13#10 +
                'Click NO to keep your personal data for future installations.',
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
