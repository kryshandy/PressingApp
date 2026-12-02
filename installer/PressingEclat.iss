; Installeur de Pressing Éclat (Inno Setup 6). Compilé par scripts\publish.ps1 :
;   ISCC.exe /DAppVersion=3.0.0 /DSourceDir=<dist\3.0.0\PressingEclat> /DOutputDir=<dist\3.0.0> installer\PressingEclat.iss
; Le setup ne contient JAMAIS de fichier .env : seul .env.example est embarqué. Le .env du serveur est importé
; (copié, jamais écrasé) depuis un fichier choisi par l'utilisateur, ou déposé à la main.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #error SourceDir doit pointer vers le dossier PressingEclat publié (/DSourceDir=...).
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif

[Setup]
AppId={{6C1E8F2A-4B7D-4E59-9A31-5D0C7E2B8F14}
AppName=Pressing Éclat
AppVersion={#AppVersion}
AppVerName=Pressing Éclat {#AppVersion}
AppPublisher=Pressing Éclat
DefaultDirName={autopf}\PressingEclat
DefaultGroupName=Pressing Éclat
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=PressingEclat-Setup-{#AppVersion}
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\PressingEclat.exe
UninstallDisplayName=Pressing Éclat
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"; GroupDescription: "Raccourcis :"

[Files]
; Jamais de .env, de journaux, de base de données ni de clé : le dossier publié n'en contient pas et on les exclut quand même.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: ".env,.env.local,jwt.key,*.db,*.db-wal,*.db-shm,*.lic,*.pem,logs\*"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Pressing Éclat"; Filename: "{app}\PressingEclat.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Pressing Éclat"; Filename: "{app}\PressingEclat.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\PressingEclat.exe"; Description: "Lancer Pressing Éclat"; Flags: nowait postinstall skipifsilent

[Messages]
french.FinishedLabel=L'installation de Pressing Éclat est terminée.%n%nAu premier lancement, la fenêtre « Configuration du poste » demande le rôle de cet ordinateur :%n  - « Ce poste est le serveur du pressing » : une seule fois, sur l'ordinateur qui héberge la base (il démarre l'API, le site et ngrok) ;%n  - « Se connecter au serveur » : sur tous les autres postes, avec l'adresse IP du serveur et le port 5180.%n%nLes postes clients n'ont jamais besoin de fichier .env.

[CustomMessages]
french.EnvPageTitle=Fichier de configuration du serveur
french.EnvPageDescription=Facultatif : à renseigner uniquement sur le poste SERVEUR.
french.EnvPageHelp=Si vous avez déjà le fichier .env du serveur (par exemple sur une clé USB), choisissez-le : il sera copié dans le dossier d'installation. Il n'est pas embarqué dans le setup, et un .env déjà présent n'est jamais remplacé (une mise à jour conserve votre configuration). Sur un poste client, laissez ce champ vide : un poste client n'a jamais besoin de .env.
french.EnvFileLabel=Fichier .env (facultatif) :
french.EnvFileFilter=Fichiers .env|.env;*.env|Tous les fichiers|*.*
french.EnvKept=Le fichier .env (clés et réglages du serveur) est conservé dans le dossier d'installation :%n%1%n%nSupprimez-le à la main si vous ne voulez pas le garder.

[Code]
var
  EnvPage: TInputFileWizardPage;

procedure InitializeWizard;
begin
  EnvPage := CreateInputFilePage(wpSelectDir, CustomMessage('EnvPageTitle'), CustomMessage('EnvPageDescription'), CustomMessage('EnvPageHelp'));
  EnvPage.Add(CustomMessage('EnvFileLabel'), CustomMessage('EnvFileFilter'), '');
  // Installation silencieuse : /ENVFILE="chemin" (jamais affiché, jamais journalisé).
  EnvPage.Values[0] := ExpandConstant('{param:ENVFILE|}');
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = EnvPage.ID) and (EnvPage.Values[0] <> '') and (not FileExists(EnvPage.Values[0])) then
  begin
    MsgBox('Le fichier choisi est introuvable.', mbError, MB_OK);
    Result := False;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Source, Target: String;
begin
  if CurStep = ssPostInstall then
  begin
    Source := EnvPage.Values[0];
    Target := ExpandConstant('{app}\.env');
    // Copie seulement si un fichier a été choisi ET qu'aucun .env n'existe : on n'écrase jamais.
    if (Source <> '') and (not FileExists(Target)) then
      FileCopy(Source, Target, True);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Target: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Le .env n'a pas été installé par le setup : il n'est pas supprimé. La base et les sauvegardes
    // (%LOCALAPPDATA%\Pressing, %LOCALAPPDATA%\PressingEclat, C:\ProgramData\PressingEclat) ne sont jamais touchées.
    Target := ExpandConstant('{app}\.env');
    if FileExists(Target) then
      SuppressibleMsgBox(FmtMessage(CustomMessage('EnvKept'), [Target]), mbInformation, MB_OK, IDOK);
  end;
end;
