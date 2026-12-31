; Makes Voice-Flow-Setup.exe: one file that installs Voice Flow for the person running it, with no admin rights.
#define Exe "..\out\Voice Flow\Voice Flow.exe"
#define Version GetVersionNumbersString(Exe)

[Setup]
AppId={{7C0B0C5B-6C55-4C0E-9B63-2F6B7E0D9A41}
AppName=Voice Flow
AppVersion={#Version}
AppPublisher=Voice Flow
AppPublisherURL=https://bobthebuilderrr-cloud.github.io/voice-flow/
VersionInfoVersion={#Version}
DefaultDirName={localappdata}\Programs\Voice Flow
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..
OutputBaseFilename=Voice-Flow-Setup
SetupIconFile=App\Assets\icon.ico
UninstallDisplayIcon={app}\Voice Flow.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no

[InstallDelete]
Type: filesandordirs; Name: "{app}"

[Files]
Source: "..\out\Voice Flow\*"; DestDir: "{app}"; Excludes: "\runtimes\win-x86,\runtimes\win-arm64"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Voice Flow"; Filename: "{app}\Voice Flow.exe"
Name: "{autodesktop}\Voice Flow"; Filename: "{app}\Voice Flow.exe"; Check: not Updating

[Run]
Filename: "{app}\Voice Flow.exe"; Description: "Open Voice Flow"; Flags: nowait postinstall skipifsilent
; The app updates itself by running this silently, and says how it wants to come back.
Filename: "{app}\Voice Flow.exe"; Flags: nowait; Check: Reopen('window')
Filename: "{app}\Voice Flow.exe"; Parameters: "--quiet"; Flags: nowait; Check: Reopen('quiet')

; The downloaded speech and voice models go. Settings, history and notes stay, in case it's installed again.
[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\VoiceFlow"

[Code]
function Reopen(How: String): Boolean;
begin
  Result := ExpandConstant('{param:REOPEN|}') = How;
end;

{ An update shouldn't bring back a desktop shortcut that was deleted. }
function Updating: Boolean;
begin
  Result := ExpandConstant('{param:REOPEN|}') <> '';
end;

{ A running copy would keep its files locked, and closing its window only hides it. }
procedure CloseVoiceFlow;
var Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im "Voice Flow.exe"', '', SW_HIDE, ewWaitUntilTerminated, Code);
  if Code = 0 then Sleep(800);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseVoiceFlow;
  Result := '';
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then
  begin
    CloseVoiceFlow;
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Voice Flow');
  end;
end;
