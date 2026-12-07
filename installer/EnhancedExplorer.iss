; Inno Setup 6 script for Enhanced Explorer.
; Build: installer\build.ps1 (publishes the app, then runs ISCC with SourceDir/AppVersion).
; Per-user install (no admin needed), so the built-in GitHub updater can overwrite the files.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #error SourceDir must point at the dotnet publish output
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif

[Setup]
AppId={{6B0E5F7A-3C1D-4E8B-9A2F-EE0E5A1B7C42}
AppName=Enhanced Explorer
AppVersion={#AppVersion}
AppVerName=Enhanced Explorer {#AppVersion}
AppPublisher=ParrotDeveloping
AppPublisherURL=https://github.com/ParrotDeveloping/EnhancedExplorer
AppSupportURL=https://github.com/ParrotDeveloping/EnhancedExplorer/issues
AppUpdatesURL=https://github.com/ParrotDeveloping/EnhancedExplorer/releases
DefaultDirName={localappdata}\Programs\Enhanced Explorer
DefaultGroupName=Enhanced Explorer
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=EnhancedExplorer-Setup-v{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\EnhancedExplorer.exe
LicenseFile={#SourceDir}\LICENSE.txt
CloseApplications=yes

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Enhanced Explorer"; Filename: "{app}\EnhancedExplorer.exe"
Name: "{group}\{cm:UninstallProgram,Enhanced Explorer}"; Filename: "{uninstallexe}"
Name: "{userdesktop}\Enhanced Explorer"; Filename: "{app}\EnhancedExplorer.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\EnhancedExplorer.exe"; Description: "{cm:LaunchProgram,Enhanced Explorer}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; loader files downloaded by the app (settings in %APPDATA% are kept)
Type: filesandordirs; Name: "{app}\loader"

[Code]
function HasDesktopRuntime10: Boolean;
var
  FindRec: TFindRec;
begin
  Result := FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), FindRec);
  if Result then FindClose(FindRec);
end;

function InitializeSetup: Boolean;
var
  Code: Integer;
begin
  Result := True;
  if not HasDesktopRuntime10 then
  begin
    if MsgBox('Enhanced Explorer için .NET 10 Desktop Runtime (x64) gerekiyor ve bu bilgisayarda bulunamadı.' + #13#10#13#10 +
              'İndirme sayfası açılsın mı? Kurulum yine de devam eder.' + #13#10#13#10 +
              '.NET 10 Desktop Runtime (x64) is required. Open the download page?',
              mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;
