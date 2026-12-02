; The Book v1.1 - a Utharam product (Inno Setup 6)
;
; Builds TheBook-1.1.0-setup.exe from the self-contained win-x64 publish output.
; Per-user only: no admin rights, no registry-wide changes, no Store, no
; network calls. Uninstalling removes only the app files; books live in
; Documents\The Book and app state in %LOCALAPPDATA%\TheBook and survive.
;
; Build the publish output first:
;   dotnet publish src/TheBook.App/TheBook.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false
; Then compile with:
;   "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\TheBook.iss

#define AppName "The Book"
#define AppVersion "1.1.0"
#define AppPublisher "Utharam"
#define AppPublisherURL "https://utharam.in"
#define AppExe "TheBook.App.exe"
#define PublishDir "..\src\TheBook.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\"

[Setup]
AppId={{7A3C2B91-4E6D-4F8A-9C05-1B2D3E4F5A6B}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppPublisherURL}
AppSupportURL={#AppPublisherURL}
AppUpdatesURL={#AppPublisherURL}
DefaultDirName={localappdata}\Programs\Utharam\TheBook
DefaultGroupName={#AppName}
; Per-user: lowest privileges, no admin prompt.
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
OutputDir=..\dist
OutputBaseFilename=TheBook-{#AppVersion}-setup
SetupIconFile=..\src\TheBook.App\Assets\AppIcon.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#AppExe}
; Uninstall leaves user data alone: no [InstallDelete]/[UninstallDelete]
; entries target Documents\The Book or %LOCALAPPDATA%\TheBook.

[Files]
Source: "{#PublishDir}*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs replacesameversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Messages]
; Make the per-user scope explicit in the wizard.
SelectDirDesc=Where should {#AppName} be installed?
SelectDirLabel3=Setup will install {#AppName} for the current Windows user only (no administrator rights are needed).
