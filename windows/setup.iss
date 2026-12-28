; Builds dist\Isoletta-Setup.exe from dist\Isoletta. Called by package.ps1; needs Inno Setup 6.
; Installs for the current user, so Windows does not ask for an administrator.
#define Exe "..\dist\Isoletta\Isoletta.exe"
#define Version Copy(GetVersionNumbersString(Exe), 1, RPos(".", GetVersionNumbersString(Exe)) - 1)

[Setup]
AppId={{7D0B8B5E-3C0E-4B52-9A57-6B1E5C9A2F41}
AppName=Isoletta
AppVersion={#Version}
AppVerName=Isoletta {#Version}
AppPublisher=Isoletta
AppPublisherURL=https://ugurshelby.github.io/isoletta/
AppSupportURL=https://github.com/ugurshelby/isoletta/issues
AppUpdatesURL=https://github.com/ugurshelby/isoletta/releases/latest
VersionInfoVersion={#Version}
PrivilegesRequired=lowest
MinVersion=10.0.19041
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; The same place the ZIP guide has always named, so an extracted copy becomes an installed one.
DefaultDirName={localappdata}\Programs\Isoletta
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
ShowLanguageDialog=no
WizardStyle=modern
SetupIconFile=Isoletta.ico
UninstallDisplayIcon={app}\Isoletta.exe
UninstallDisplayName=Isoletta
Compression=lzma2/max
SolidCompression=yes
; QuitIsoletta below closes the app, so the note is saved first.
CloseApplications=no
OutputDir=..\dist
OutputBaseFilename=Isoletta-Setup

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Messages]
en.WizardSelectTasks=Install Isoletta
en.SelectTasksDesc=For your account only. No administrator password is needed.
en.SelectTasksLabel2=If Isoletta is open, it closes by itself. Your note and settings stay.
tr.WizardSelectTasks=Isoletta'yı kur
tr.SelectTasksDesc=Yalnızca senin hesabın için. Yönetici parolası gerekmez.
tr.SelectTasksLabel2=Isoletta açıksa kendiliğinden kapanır. Notun ve ayarların kalır.

[CustomMessages]
en.StillOpen=Isoletta is still open. Quit it from its tray icon, then try again.
tr.StillOpen=Isoletta hâlâ açık. Tepsi simgesinden çık, sonra yeniden dene.
en.NotClosed=Isoletta could not be closed. Nothing was changed.
tr.NotClosed=Isoletta kapatılamadı. Hiçbir şey değiştirilmedi.
en.RemoveData=Also delete your note and settings?%n%nChoose No to keep them for a later installation.
tr.RemoveData=Notun ve ayarların da silinsin mi?%n%nDaha sonra yeniden kurarsan kullanmak için Hayır'ı seç.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\dist\Isoletta\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{userprograms}\Isoletta"; Filename: "{app}\Isoletta.exe"
Name: "{userdesktop}\Isoletta"; Filename: "{app}\Isoletta.exe"; Tasks: desktopicon

[UninstallDelete]
; Setup did not create this folder if it was extracted from the ZIP.
Type: dirifempty; Name: "{app}"

[Run]
Filename: "{app}\Isoletta.exe"; Description: "{cm:LaunchProgram,Isoletta}"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  WM_CLOSE = $0010;

function FindWindowEx(Parent, After: HWND; ClassName: Integer; Title: String): HWND;
  external 'FindWindowExW@user32.dll stdcall';
function GetClassName(Window: HWND; Name: String; Size: Integer): Integer;
  external 'GetClassNameW@user32.dll stdcall';

function Running: Boolean;
begin
  Result := CheckForMutexes('Local\Isoletta.Sidebar');
end;

// An Explorer window of the folder has the same title, so the window class is compared too.
procedure AskToClose;
var
  Window: HWND;
  Name: String;
  Size: Integer;
begin
  Window := FindWindowEx(0, 0, 0, 'Isoletta');
  while Window <> 0 do
  begin
    Name := StringOfChar(' ', 256);
    Size := GetClassName(Window, Name, 256);
    if Pos('HwndWrapper[Isoletta', Copy(Name, 1, Size)) = 1 then
      PostMessage(Window, WM_CLOSE, 0, 0);
    Window := FindWindowEx(0, Window, 0, 'Isoletta');
  end;
end;

// Any running copy counts, also one from another folder: a second copy would only show the first.
function QuitIsoletta: Boolean;
var
  Wait: Integer;
begin
  Result := not Running;
  while not Result do
  begin
    AskToClose;
    for Wait := 1 to 50 do
      if Running then Sleep(200);
    Result := not Running;
    // The process still needs a moment to let go of its files.
    if Result then Sleep(1500)
    else if SuppressibleMsgBox(CustomMessage('StillOpen'), mbError, MB_RETRYCANCEL, IDCANCEL) <> IDRETRY then Exit;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if not QuitIsoletta then Result := CustomMessage('NotClosed');
end;

// The first page is the only one before the installation.
procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Entry: String;
begin
  // Start with Windows stays as the user chose it, but starts this copy and not an extracted one.
  // An entry with its own arguments was written by the user.
  if (CurStep = ssPostInstall) and RegQueryStringValue(HKCU, RunKey, 'Isoletta', Entry) then
    if (Entry <> '') and (Pos('\isoletta.exe"', Lowercase(Entry)) = Length(Entry) - 13) then
      RegWriteStringValue(HKCU, RunKey, 'Isoletta', '"' + ExpandConstant('{app}\Isoletta.exe') + '"');
end;

function InitializeUninstall: Boolean;
begin
  Result := QuitIsoletta;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Entry: String;
begin
  if (CurUninstallStep = usUninstall) and RegQueryStringValue(HKCU, RunKey, 'Isoletta', Entry) then
    if Pos(Lowercase(ExpandConstant('"{app}\Isoletta.exe"')), Lowercase(Entry)) = 1 then
      RegDeleteValue(HKCU, RunKey, 'Isoletta');
  if (CurUninstallStep = usPostUninstall) and DirExists(ExpandConstant('{localappdata}\Isoletta')) then
    if SuppressibleMsgBox(CustomMessage('RemoveData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DelTree(ExpandConstant('{localappdata}\Isoletta'), True, True, True);
end;
