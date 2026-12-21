; Installeur Windows de ZeLynk (Inno Setup 6).
; Compilé par la CI : iscc /DAppVersion=x.y.z /DSourceDir=<publication> /DOutputDir=<sortie> ZeLynk.iss
; Par défaut installation pour l'utilisateur courant, sans droits administrateur.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef FileVersion
  #define FileVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\artifacts\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\artifacts"
#endif
#ifndef VigemSetup
  #define VigemSetup ""
#endif

#define AppName "ZeLynk"
#define AppExe "ZeLynk.exe"
#define AppPublisher "ZELYVARO"
#define AppUrl "https://github.com/PrimeSyntaxTiktok/ZeLynk"

[Setup]
AppId={{6E3B7C4A-2F1D-4C8B-9A57-5D0E8B1F2A63}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#FileVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoProductName={#AppName}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename=ZeLynk-Windows-x64-Setup
SetupIconFile=..\..\assets\zelynk.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=yes
RestartApplications=yes
UsePreviousTasks=yes
LicenseFile=..\..\LICENSE

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
fr.TaskAutostart=Démarrer ZeLynk avec Windows
en.TaskAutostart=Start ZeLynk with Windows
fr.TaskFirewall=Autoriser ZeLynk dans le pare-feu Windows (réseaux privés uniquement)
en.TaskFirewall=Allow ZeLynk through Windows Firewall (private networks only)
fr.TaskVigem=Installer le pilote de manette virtuelle ViGEmBus (pilote signé, droits administrateur demandés)
en.TaskVigem=Install the ViGEmBus virtual gamepad driver (signed driver, administrator rights requested)
fr.GroupOptions=Options :
en.GroupOptions=Options:
fr.GroupDrivers=Pilotes :
en.GroupDrivers=Drivers:
fr.InstallingVigem=Installation du pilote ViGEmBus…
en.InstallingVigem=Installing the ViGEmBus driver…
fr.FirewallRule=Ajout de la règle de pare-feu…
en.FirewallRule=Adding the firewall rule…
fr.RemoveData=Supprimer aussi les réglages, les appareils associés et la clé de ce PC ?%n%nChoisis « Non » pour les garder en cas de réinstallation.
en.RemoveData=Also remove settings, paired devices and this PC's key?%n%nChoose "No" to keep them for a reinstall.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "{cm:TaskAutostart}"; GroupDescription: "{cm:GroupOptions}"; Flags: unchecked
Name: "firewall"; Description: "{cm:TaskFirewall}"; GroupDescription: "{cm:GroupOptions}"; Check: IsAdminInstallMode
#if VigemSetup != ""
Name: "vigem"; Description: "{cm:TaskVigem}"; GroupDescription: "{cm:GroupDrivers}"; Flags: unchecked; Check: not VigemInstalled
#endif

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
#if VigemSetup != ""
Source: "{#VigemSetup}"; DestDir: "{tmp}"; DestName: "ViGEmBus_Setup.exe"; Flags: deleteafterinstall; Tasks: vigem
#endif

[InstallDelete]
; La version portable ne doit jamais être confondue avec une installation.
Type: files; Name: "{app}\zelynk.portable"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Uniquement à la première installation : ensuite c'est le réglage de l'application qui décide.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "ZeLynk"; ValueData: """{app}\{#AppExe}"" --minimized"; Tasks: autostart; Check: IsFreshInstall

[Run]
#if VigemSetup != ""
Filename: "{tmp}\ViGEmBus_Setup.exe"; Parameters: "/passive /norestart"; StatusMsg: "{cm:InstallingVigem}"; Flags: shellexec waituntilterminated; Tasks: vigem
#endif
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""ZeLynk"""; Flags: runhidden; Tasks: firewall
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""ZeLynk"" dir=in action=allow program=""{app}\{#AppExe}"" enable=yes profile=private"; StatusMsg: "{cm:FirewallRule}"; Flags: runhidden; Tasks: firewall
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im {#AppExe}"; Flags: runhidden; RunOnceId: "KillApp"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""ZeLynk"""; Flags: runhidden; RunOnceId: "Firewall"; Check: IsAdminInstallMode

[Code]
var
  FreshInstall: Boolean;

function InitializeSetup(): Boolean;
var
  Key: String;
begin
  Key := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6E3B7C4A-2F1D-4C8B-9A57-5D0E8B1F2A63}_is1';
  FreshInstall := not (RegKeyExists(HKCU, Key) or RegKeyExists(HKLM, Key));
  Result := True;
end;

function IsFreshInstall(): Boolean;
begin
  Result := FreshInstall;
end;

function VigemInstalled(): Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\ViGEmBus');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'ZeLynk');
    if (not UninstallSilent) and (MsgBox(CustomMessage('RemoveData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
      DelTree(ExpandConstant('{localappdata}\ZeLynk'), True, True, True);
  end;
end;
