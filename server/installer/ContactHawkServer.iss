; ContactHawk Server for Windows: installs the server as a Windows service (starts with Windows),
; opens port 8592 on private networks and opens the web panel.
;   iscc /DMyAppVersion=0.1.0 /DSourceDir=..\..\dist-server\win-x64 server\installer\ContactHawkServer.iss

#ifndef MyAppVersion
  #define MyAppVersion "0.1.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\dist-server\win-x64"
#endif
#define MyAppName "ContactHawk Server"
#define MyExe "ContactHawkServer.exe"
#define Service "ContactHawkServer"

[Setup]
AppId={{1A2A36E5-8BA1-42C6-B3E4-C196FD6347BF}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=Bytehawk Studio
AppPublisherURL=https://github.com/adamglassner/ContactHawk
DefaultDirName={autopf}\ContactHawk Server
DefaultGroupName=ContactHawk Server
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\..\dist-server
OutputBaseFilename=ContactHawkServer-{#MyAppVersion}-Setup
SetupIconFile=..\..\src\ContactHawk.Desktop\Assets\contacthawk.ico
UninstallDisplayIcon={app}\{#MyExe}
UninstallDisplayName={#MyAppName}
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "firewall"; Description: "Let phones and other computers on my network connect (open port 8592 on private networks)"

[Dirs]
Name: "{commonappdata}\ContactHawk Server"

[Files]
Source: "{#SourceDir}\{#MyExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\wwwroot\*"; DestDir: "{app}\wwwroot"; Flags: ignoreversion recursesubdirs createallsubdirs

[INI]
Filename: "{group}\ContactHawk Server panel.url"; Section: "InternetShortcut"; Key: "URL"; String: "http://localhost:8592"
Filename: "{autodesktop}\ContactHawk Server panel.url"; Section: "InternetShortcut"; Key: "URL"; String: "http://localhost:8592"

[Icons]
Name: "{group}\Uninstall ContactHawk Server"; Filename: "{uninstallexe}"; Comment: "Remove ContactHawk Server (asks whether to keep its data)"

[UninstallDelete]
Type: files; Name: "{group}\ContactHawk Server panel.url"
Type: files; Name: "{autodesktop}\ContactHawk Server panel.url"
Type: dirifempty; Name: "{group}"

[Run]
Filename: "{sys}\sc.exe"; Parameters: "create {#Service} binPath= ""\""{app}\{#MyExe}\"""" start= delayed-auto DisplayName= ""{#MyAppName}"""; Flags: runhidden; Check: not ServiceExists
Filename: "{sys}\sc.exe"; Parameters: "description {#Service} ""Contacts sync, shared address books and CardDAV for ContactHawk. Web panel: http://localhost:8592"""; Flags: runhidden
; The service's environment: where to keep data (set after the service exists)
Filename: "{sys}\reg.exe"; Parameters: "add ""HKLM\SYSTEM\CurrentControlSet\Services\{#Service}"" /v Environment /t REG_MULTI_SZ /d ""CH_DATA={commonappdata}\ContactHawk Server"" /f"; Flags: runhidden
Filename: "{sys}\sc.exe"; Parameters: "failure {#Service} reset= 86400 actions= restart/3000/restart/3000/restart/10000"; Flags: runhidden
Filename: "{sys}\sc.exe"; Parameters: "failureflag {#Service} 1"; Flags: runhidden
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""ContactHawk Server"""; Flags: runhidden; Tasks: firewall
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""ContactHawk Server"" dir=in action=allow protocol=TCP localport=8592 profile=private,domain"; Flags: runhidden; Tasks: firewall
Filename: "{sys}\sc.exe"; Parameters: "start {#Service}"; Flags: runhidden
Filename: "http://localhost:8592"; Description: "Open the ContactHawk Server web panel"; Flags: postinstall shellexec nowait skipifsilent

[UninstallRun]
Filename: "{sys}\sc.exe"; Parameters: "stop {#Service}"; Flags: runhidden; RunOnceId: "StopService"
Filename: "{sys}\timeout.exe"; Parameters: "/t 3 /nobreak"; Flags: runhidden; RunOnceId: "Wait"
Filename: "{sys}\sc.exe"; Parameters: "delete {#Service}"; Flags: runhidden; RunOnceId: "DeleteService"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""ContactHawk Server"""; Flags: runhidden; RunOnceId: "Firewall"

[Messages]
FinishedLabel=ContactHawk Server is installed and running as a Windows service. It starts with Windows, even before anyone signs in.%n%nYour data is kept in C:\ProgramData\ContactHawk Server (uninstalling keeps it).

[Code]
var DeleteData: Boolean;

function ServiceExists: Boolean;
var Code: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\sc.exe'), 'query {#Service}', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  // Upgrading: stop the running service so its files can be replaced
  if ServiceExists then
  begin
    Exec(ExpandConstant('{sys}\sc.exe'), 'stop {#Service}', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(3000);
  end;
  Result := '';
end;

// Uninstalling keeps the data unless asked: "Also delete the server's data?" (default No), or
// unins000.exe /SILENT /DELETEDATA=1 (used by the Bytehawk Studio Launcher).
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var DataDir: String;
begin
  DataDir := ExpandConstant('{commonappdata}\ContactHawk Server');
  if CurUninstallStep = usUninstall then
  begin
    DeleteData := ExpandConstant('{param:DELETEDATA|0}') = '1';
    if (not DeleteData) and (not UninstallSilent) and DirExists(DataDir) then
      DeleteData := MsgBox('Also delete the server''s data?' + #13#10#13#10 +
        'This removes every account and everything synced to this server (' + DataDir + '). ' +
        'Phones and PCs keep their own copy of their data.' + #13#10#13#10 +
        'Choose No to keep it, so a reinstall picks up where it left off.',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
  end;
  if (CurUninstallStep = usPostUninstall) and DeleteData then
    DelTree(DataDir, True, True, True);
end;
