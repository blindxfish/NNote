; NNote installer (Inno Setup 6).
; Build with installer\build-installer.ps1: it publishes the app into installer\publish and passes the version.
;
; Per-user install (no admin rights), same AppId as the 1.x installer so it upgrades 1.x in place.
; Before replacing files it:
;   1. asks a running NNote 2 to save and exit ("NNote.exe --quit"),
;   2. copies the notes open in a running NNote 1.x (which never saved them) into NNote 2, then closes it
;      ("NNote.exe --import-legacy").

#ifndef MyAppVersion
  #define MyAppVersion GetVersionNumbersString(AddBackslash(SourcePath) + "publish\NNote.dll")
#endif
#ifndef MyAppName
  #define MyAppName "NNote"
#endif
#ifndef MyAppId
  ; Same AppId as the NNote 1.x installer.
  #define MyAppId "{{01A51589-0B56-40C3-93C5-D7E0A37D75CF}"
#endif
#ifndef ExtraHelperArgs
  ; Extra arguments for the --quit / --import-legacy helper runs (used for testing: --data, --legacy-pid).
  #define ExtraHelperArgs ""
#endif
#define MyAppPublisher "NixonTechnicalSolutions"
#define MyAppURL "https://github.com/blindxfish/NNote"
#define MyAppExeName "NNote.exe"
#define RuntimeDownloadUrl "https://dotnet.microsoft.com/download/dotnet"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
DefaultDirName={autopf}\{#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=Output
OutputBaseFilename={#MyAppName}-{#MyAppVersion}-setup
SetupIconFile=..\NNote_Icon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startup"; Description: "Start {#MyAppName} when I sign in to Windows (your notes reopen automatically)"; GroupDescription: "Startup:"

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "License.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Same value NNote's own "Start with Windows" menu item reads and writes.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"" --startup"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent; Check: HasDesktopRuntime

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  // Exit codes of "NNote.exe --import-legacy" (see Services\LegacyImporter.cs).
  ImportNothingRunning = 0;
  ImportedBase = 100;

// NNote targets .NET 6 and rolls forward to any newer major version.
function HasDesktopRuntime(): Boolean;
var
  FindRec: TFindRec;
  Dot: Integer;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\*'), FindRec) then
  try
    repeat
      if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
      begin
        Dot := Pos('.', FindRec.Name);
        if (Dot > 1) and (StrToIntDef(Copy(FindRec.Name, 1, Dot - 1), 0) >= 6) then
          Result := True;
      end;
    until Result or not FindNext(FindRec);
  finally
    FindClose(FindRec);
  end;
end;

// Unpack the new NNote into {tmp} so it can run the --quit / --import-legacy helpers before installing.
function ExtractHelper(): Boolean;
begin
  Result := True;
  try
    ExtractTemporaryFile('{#MyAppExeName}');
    ExtractTemporaryFile('NNote.dll');
    ExtractTemporaryFile('NNote.deps.json');
    ExtractTemporaryFile('NNote.runtimeconfig.json');
  except
    Log('Could not extract the NNote helper: ' + GetExceptionMessage);
    Result := False;
  end;
end;

function RunHelper(const Exe, Args: String; var ExitCode: Integer): Boolean;
begin
  Result := Exec(Exe, Args + ' {#ExtraHelperArgs}', '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
  if Result then
    Log(Format('NNote %s exited with %d', [Args, ExitCode]))
  else
    Log(Format('Could not run NNote %s: %s', [Args, SysErrorMessage(ExitCode)]));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Helper: String;
  Code: Integer;
begin
  Result := '';
  // Without the runtime no NNote (1.x or 2) can be running, and the helper can't run either.
  if not HasDesktopRuntime() or not ExtractHelper() then
    Exit;
  Helper := ExpandConstant('{tmp}\{#MyAppExeName}');

  // 1. A running NNote 2 saves and exits by itself (closing its windows would mean "delete").
  RunHelper(Helper, '--quit', Code);

  // 2. A running NNote 1.x keeps its notes only in memory: copy them over before it is closed.
  if not RunHelper(Helper, '--import-legacy', Code) then
    Exit;
  if Code > ImportedBase then
    SuppressibleMsgBox(Format('NNote 1.x was running. Its %d open note(s) have been copied into ' +
      'NNote {#MyAppVersion} and will open when Setup finishes.', [Code - ImportedBase]),
      mbInformation, MB_OK, IDOK)
  else if (Code <> ImportNothingRunning) and (Code <> ImportedBase) then
  begin
    if SuppressibleMsgBox('NNote 1.x is running and Setup could not copy its open notes.' + #13#10 +
      'NNote 1.x does not save notes, so they will be lost when Setup closes it.' + #13#10#13#10 +
      'Copy the text of your open notes somewhere safe first.' + #13#10 +
      'Continue with Setup now?', mbError, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDNO then
      Result := 'Setup was stopped so you can save the notes that are open in NNote 1.x. ' +
        'Run Setup again when you are ready.';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    // Unticking the task also turns off a "Start with Windows" set from inside NNote.
    if not WizardIsTaskSelected('startup') then
      RegDeleteValue(HKCU, RunKey, '{#MyAppName}');

    if not HasDesktopRuntime() then
      if SuppressibleMsgBox('NNote needs the .NET Desktop Runtime (version 6 or newer), which is not installed.' + #13#10 +
        'NNote has been installed, but it will not start until the runtime is installed.' + #13#10#13#10 +
        'Open the download page now? (Choose ".NET Desktop Runtime", x64.)',
        mbInformation, MB_YESNO, IDNO) = IDYES then
        ShellExec('open', '{#RuntimeDownloadUrl}', '', '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
  DataDir: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    // Let a running NNote save and exit before its files are removed.
    if HasDesktopRuntime() and FileExists(ExpandConstant('{app}\{#MyAppExeName}')) then
      RunHelper(ExpandConstant('{app}\{#MyAppExeName}'), '--quit', Code);
    // NNote can turn on "Start with Windows" by itself (... menu), so remove it either way.
    RegDeleteValue(HKCU, RunKey, '{#MyAppName}');
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{userappdata}\NNote');
    if DirExists(DataDir) and (SuppressibleMsgBox('Do you also want to delete your notes?' + #13#10#13#10 +
      'They are stored in ' + DataDir + '.' + #13#10 +
      'Choose No to keep them; they come back if you install NNote again.',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
      DelTree(DataDir, True, True, True);
  end;
end;
