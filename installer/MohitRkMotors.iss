#define MyAppName "Mohit RK Motors Billing"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Mohit RK Motors"
#define MyAppExeName "MohitRkMotorsBilling.exe"

[Setup]
AppId={{7B6F8C1E-9E2A-4D53-9A41-61C4F28E9B01}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\MohitRkMotorsBilling
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=output
OutputBaseFilename=MohitRkMotors-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\MohitRkMotors.Billing.App\Assets\app.ico
PrivilegesRequired=admin
; Minimum OS: Windows 7 Service Pack 1 (6.1.7601)
MinVersion=6.1sp1

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\src\MohitRkMotors.Billing.App\bin\Release\net48\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{commondesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
function IsDotNet48Installed(): Boolean;
var
  release: Cardinal;
begin
  Result := False;
  if RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', release) then
  begin
    // 528040 = .NET Framework 4.8
    Result := (release >= 528040);
  end;
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  if not IsDotNet48Installed() then
  begin
    if MsgBox(
      'Microsoft .NET Framework 4.8 is required to run ' + '{#MyAppName}' + ' on Windows 7.' + #13#10 + #13#10 +
      'Please install the Microsoft .NET Framework 4.8 Offline Installer (ndp48-x86-x64-allos-enu.exe) first, then re-run this setup.' + #13#10 + #13#10 +
      'Do you want to continue installation anyway?',
      mbConfirmation, MB_YESNO) = IDNO then
    begin
      Result := False;
    end;
  end;
end;
