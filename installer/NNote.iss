; Inno Setup script for NNote (Inno Setup 6.3+ or 7.x).
;
; Normally built by ..\build-installer.ps1, which publishes the app first and
; passes the version and publish folder in:
;   ISCC /DAppVersion=1.2.3 /DPublishDir=<path to publish\win-x64> NNote.iss

#ifndef AppVersion
  #error AppVersion is not defined. Build with ..\build-installer.ps1 or pass /DAppVersion=x.y.z to ISCC.
#endif
#ifndef PublishDir
  #define PublishDir "..\publish\win-x64"
#endif

#define AppName      "NNote"
#define AppExeName   "NNote.exe"
#define AppPublisher "Nixon"
#define AppURL       "https://github.com/blindxfish/NNote"

[Setup]
; AppId identifies the app for upgrades and uninstall. Never change it.
AppId={{C1B6B4D5-D2EB-4C4C-9A96-B2055298EABA}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup

; Per-user install by default (no admin prompt); the user can choose
; "Install for all users" in a dialog to install into Program Files.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes

; The app is published self-contained for win-x64.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0

SetupIconFile=..\NNote_Icon.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName}
WizardStyle=modern

; Close a running NNote before upgrading or uninstalling.
CloseApplications=yes
RestartApplications=no

OutputDir=..\dist
OutputBaseFilename=NNote-{#AppVersion}-setup-x64
Compression=lzma2/ultra64
SolidCompression=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
