; Installeur de Pressing Éclat (Inno Setup 6). Compilé par scripts\publish.ps1 :
;   ISCC.exe /DAppVersion=3.1.0 /DSourceDir=<dist\3.1.0\PressingEclat> /DOutputDir=<dist\3.1.0> installer\PressingEclat.iss
;
; Rôle serveur : l'installeur embarque PostgreSQL (dossier pgsql\) et l'installe comme service Windows local
; (127.0.0.1), crée la base « pressing » et renseigne le .env. Aucune base externe (XAMPP, WAMP, MySQL...) n'est
; nécessaire. Les migrations EF Core s'appliquent automatiquement au premier démarrage de l'API.
; Rôle client : seul PressingEclat.exe est nécessaire, aucun serveur de base n'est installé.
;
; L'installation EXIGE une clé d'activation officielle (licence signée par l'éditeur) : le setup affiche le code
; d'installation de l'ordinateur, puis vérifie la clé saisie (signature, échéance et, pour le serveur, le code
; d'installation) avec PressingEclat.exe --setup-licence avant de copier le moindre fichier.
; Le setup ne contient JAMAIS de fichier .env : la configuration du serveur est importée (fichier .env, jamais écrasé)
; ou saisie dans les pages « Configuration avancée » (paiements, e-mails, WhatsApp), modifiable ensuite dans
; Paramètres → Intégrations.
;
; Installation silencieuse : /CLE="chemin\licence.lic" (obligatoire), /ROLE=serveur|client, /SERVEUR=192.168.1.10,
; /ENVFILE="chemin\.env". Les secrets ne sont jamais écrits dans le journal du setup.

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
; L'installation du serveur PostgreSQL comme service Windows exige les droits administrateur.
PrivilegesRequired=admin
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
LicenseFile=CONTRAT-LICENCE.txt

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"; GroupDescription: "Raccourcis :"

[Files]
; L'exécutable est extrait seul dans {tmp} pendant l'assistant pour calculer le code d'installation et vérifier la clé.
Source: "{#SourceDir}\PressingEclat.exe"; Flags: dontcopy
; Jamais de .env, de journaux, de base de données ni de clé : le dossier publié n'en contient pas et on les exclut quand même.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: ".env,.env.local,jwt.key,*.db,*.db-wal,*.db-shm,*.lic,*.dump,*.pem,logs\*,pgsql\data\*"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Pressing Éclat"; Filename: "{app}\PressingEclat.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Pressing Éclat"; Filename: "{app}\PressingEclat.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
; runasoriginaluser : l'application démarre sans élévation (le serveur PostgreSQL, lui, est déjà un service Windows).
Filename: "{app}\PressingEclat.exe"; Description: "Lancer Pressing Éclat"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Messages]
french.FinishedLabel=L'installation de Pressing Éclat est terminée et activée.%n%nSur le serveur, PostgreSQL est installé comme service Windows local, puis l'API, le site client et le tunnel démarrent avec le Desktop. Les intégrations (paiements, e-mails, WhatsApp) se modifient à tout moment dans Paramètres → Intégrations ; la licence dans Paramètres → Licence.

[CustomMessages]
french.RoleTitle=Rôle de cet ordinateur
french.RoleDescription=Un seul ordinateur est le serveur du pressing ; les autres s'y connectent.
french.RoleServer=Serveur du pressing (héberge la base, l'API et le site client)
french.RoleClient=Poste de caisse connecté au serveur
french.ServerAddressTitle=Adresse du serveur
french.ServerAddressDescription=Ordinateur serveur auquel ce poste se connecte.
french.ServerAddressHelp=Indiquez l'adresse IP du serveur sur le réseau local (affichée dans Paramètres → Serveur et webhooks du serveur) et le port de l'API (5180 par défaut).
french.ActivationTitle=Activation
french.ActivationDescription=Une clé d'activation officielle est nécessaire pour installer Pressing Éclat.
french.EnvPageTitle=Configuration du serveur
french.EnvPageDescription=Facultatif : reprenez le fichier .env d'une installation existante.
french.EnvPageHelp=Si vous avez déjà le fichier .env du serveur (par exemple sur une clé USB), choisissez-le : il sera copié dans le dossier d'installation et les pages suivantes seront passées. Un .env déjà présent n'est jamais remplacé. Sinon, laissez vide et renseignez la configuration avancée.
french.EnvFileLabel=Fichier .env (facultatif) :
french.EnvFileFilter=Fichiers .env|.env;*.env|Tous les fichiers|*.*
french.PayTitle=Configuration avancée : paiements en ligne
french.PayDescription=Agrégateurs Mobile Money (Orange Money, MTN MoMo). Tout est facultatif et modifiable plus tard.
french.MailTitle=Configuration avancée : e-mails
french.MailDescription=Messagerie du pressing pour les confirmations, reçus et rappels.
french.WaTitle=Configuration avancée : WhatsApp
french.WaDescription=Rappels et confirmations envoyés depuis le numéro du pressing.
french.EnvKept=Le fichier .env (clés et réglages du serveur) et la licence sont conservés dans le dossier d'installation :%n%1%n%nSupprimez-les à la main si vous ne voulez pas les garder.

[Code]
var
  RolePage: TInputOptionWizardPage;
  ServerPage: TInputQueryWizardPage;
  ActivationPage: TWizardPage;
  CodeEdit: TNewEdit;
  KeyMemo: TNewMemo;
  ResultLabel: TNewStaticText;
  EnvPage: TInputFileWizardPage;
  PayPage, MailPage, WaPage: TInputQueryWizardPage;
  KeyValid: Boolean;

function IsServer: Boolean;
begin
  Result := RolePage.SelectedValueIndex = 0;
end;

function ToolPath: String;
begin
  Result := ExpandConstant('{tmp}\PressingEclat.exe');
end;

function ReadUtf8(const FileName: String): String;
var
  Raw: AnsiString;
begin
  Result := '';
  if LoadStringFromFile(FileName, Raw) then
    // Écrit en UTF-8 sans BOM par PressingEclat.exe.
    Result := UTF8Decode(Raw);
end;

procedure ShowInstallationCode;
var
  Output: String;
  Code: Integer;
begin
  if CodeEdit.Text <> '' then
    Exit;
  ExtractTemporaryFile('PressingEclat.exe');
  Output := ExpandConstant('{tmp}\code-installation.txt');
  if Exec(ToolPath, '--setup-code "' + Output + '"', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then
    CodeEdit.Text := Trim(ReadUtf8(Output))
  else
    CodeEdit.Text := 'indisponible';
end;

procedure LoadKeyFile(Sender: TObject);
var
  FileName: String;
  Raw: AnsiString;
begin
  FileName := '';
  if GetOpenFileName('Choisir la clé d''activation', FileName, '', 'Clé d''activation (*.lic;*.txt)|*.lic;*.txt|Tous les fichiers|*.*', 'lic') then
    if LoadStringFromFile(FileName, Raw) then
      KeyMemo.Text := String(Raw);
end;

function VerifyKey(var Message: String): Boolean;
var
  KeyFile, Output, Role: String;
  Code: Integer;
  Lines: String;
begin
  Result := False;
  Message := '';
  if Trim(KeyMemo.Text) = '' then
  begin
    Message := 'Collez la clé d''activation reçue de votre revendeur, ou chargez le fichier .lic.';
    Exit;
  end;
  ExtractTemporaryFile('PressingEclat.exe');
  KeyFile := ExpandConstant('{tmp}\cle-activation.lic');
  Output := ExpandConstant('{tmp}\verification.txt');
  SaveStringToFile(KeyFile, AnsiString(Trim(KeyMemo.Text)), False);
  if IsServer then Role := 'server' else Role := 'client';
  if not Exec(ToolPath, '--setup-licence "' + KeyFile + '" "' + Output + '" ' + Role, '', SW_HIDE, ewWaitUntilTerminated, Code) then
  begin
    Message := 'La vérification de la clé n''a pas pu être lancée.';
    Exit;
  end;
  Lines := ReadUtf8(Output);
  // Première ligne : OK ou ERREUR ; ensuite le message. Le code de retour fait foi (0 = clé valide).
  if Pos(#10, Lines) > 0 then
    Message := Trim(Copy(Lines, Pos(#10, Lines) + 1, Length(Lines)))
  else
    Message := Trim(Lines);
  if Message = '' then
    Message := 'Clé d''activation refusée.';
  Result := Code = 0;
end;

procedure InitializeWizard;
var
  Intro, CodeLabel, KeyLabel: TNewStaticText;
  LoadButton: TNewButton;
begin
  RolePage := CreateInputOptionPage(wpSelectDir, CustomMessage('RoleTitle'), CustomMessage('RoleDescription'),
    'Choisissez le rôle de cet ordinateur.', True, False);
  RolePage.Add(CustomMessage('RoleServer'));
  RolePage.Add(CustomMessage('RoleClient'));
  if LowerCase(ExpandConstant('{param:ROLE|serveur}')) = 'client' then
    RolePage.SelectedValueIndex := 1
  else
    RolePage.SelectedValueIndex := 0;

  ServerPage := CreateInputQueryPage(RolePage.ID, CustomMessage('ServerAddressTitle'), CustomMessage('ServerAddressDescription'),
    CustomMessage('ServerAddressHelp'));
  ServerPage.Add('Adresse IP du serveur :', False);
  ServerPage.Add('Port de l''API :', False);
  ServerPage.Values[0] := ExpandConstant('{param:SERVEUR|}');
  ServerPage.Values[1] := ExpandConstant('{param:PORT|5180}');

  ActivationPage := CreateCustomPage(ServerPage.ID, CustomMessage('ActivationTitle'), CustomMessage('ActivationDescription'));

  Intro := TNewStaticText.Create(ActivationPage);
  Intro.Parent := ActivationPage.Surface;
  Intro.AutoSize := False;
  Intro.WordWrap := True;
  Intro.Width := ActivationPage.SurfaceWidth;
  Intro.Height := ScaleY(40);
  Intro.Caption := '1. Transmettez le code d''installation ci-dessous à votre revendeur (sélectionnez-le puis Ctrl+C).' + #13#10 +
                   '2. Collez la clé d''activation reçue, ou chargez le fichier .lic.';

  CodeLabel := TNewStaticText.Create(ActivationPage);
  CodeLabel.Parent := ActivationPage.Surface;
  CodeLabel.Top := Intro.Top + Intro.Height + ScaleY(6);
  CodeLabel.Caption := 'Code d''installation de cet ordinateur :';

  CodeEdit := TNewEdit.Create(ActivationPage);
  CodeEdit.Parent := ActivationPage.Surface;
  CodeEdit.Top := CodeLabel.Top + CodeLabel.Height + ScaleY(4);
  CodeEdit.Width := ScaleX(220);
  CodeEdit.ReadOnly := True;
  CodeEdit.Font.Style := [fsBold];

  KeyLabel := TNewStaticText.Create(ActivationPage);
  KeyLabel.Parent := ActivationPage.Surface;
  KeyLabel.Top := CodeEdit.Top + CodeEdit.Height + ScaleY(12);
  KeyLabel.Caption := 'Clé d''activation :';

  LoadButton := TNewButton.Create(ActivationPage);
  LoadButton.Parent := ActivationPage.Surface;
  LoadButton.Caption := 'Charger un fichier .lic…';
  LoadButton.Width := ScaleX(170);
  LoadButton.Height := ScaleY(24);
  LoadButton.Left := ActivationPage.SurfaceWidth - LoadButton.Width;
  LoadButton.Top := KeyLabel.Top - ScaleY(4);
  LoadButton.OnClick := @LoadKeyFile;

  KeyMemo := TNewMemo.Create(ActivationPage);
  KeyMemo.Parent := ActivationPage.Surface;
  KeyMemo.Top := KeyLabel.Top + KeyLabel.Height + ScaleY(8);
  KeyMemo.Width := ActivationPage.SurfaceWidth;
  KeyMemo.Height := ScaleY(70);
  KeyMemo.ScrollBars := ssVertical;
  KeyMemo.WordWrap := True;

  ResultLabel := TNewStaticText.Create(ActivationPage);
  ResultLabel.Parent := ActivationPage.Surface;
  ResultLabel.AutoSize := False;
  ResultLabel.WordWrap := True;
  ResultLabel.Top := KeyMemo.Top + KeyMemo.Height + ScaleY(6);
  ResultLabel.Width := ActivationPage.SurfaceWidth;
  ResultLabel.Height := ScaleY(36);

  EnvPage := CreateInputFilePage(ActivationPage.ID, CustomMessage('EnvPageTitle'), CustomMessage('EnvPageDescription'), CustomMessage('EnvPageHelp'));
  EnvPage.Add(CustomMessage('EnvFileLabel'), CustomMessage('EnvFileFilter'), '');
  EnvPage.Values[0] := ExpandConstant('{param:ENVFILE|}');

  PayPage := CreateInputQueryPage(EnvPage.ID, CustomMessage('PayTitle'), CustomMessage('PayDescription'),
    'Moyens : camerpay, saspay, saspay-link (lien fixe) ou simulated (démonstration), séparés par des virgules.');
  PayPage.Add('Moyens de paiement en ligne :', False);
  PayPage.Add('CamerPay — jeton d''API :', True);
  PayPage.Add('CamerPay — secret du webhook :', True);
  PayPage.Add('SasPay — environnement (sandbox ou production) :', False);
  PayPage.Add('SasPay — clé d''API :', True);
  PayPage.Add('SasPay — lien de paiement fixe (facultatif) :', False);
  PayPage.Values[0] := 'simulated';
  PayPage.Values[3] := 'sandbox';

  MailPage := CreateInputQueryPage(PayPage.ID, CustomMessage('MailTitle'), CustomMessage('MailDescription'),
    'Avec Gmail ou Outlook, utilisez un mot de passe d''application (pas le mot de passe habituel). Laissez vide pour configurer plus tard.');
  MailPage.Add('Serveur SMTP (ex. smtp.gmail.com) :', False);
  MailPage.Add('Port (587 ou 465) :', False);
  MailPage.Add('Adresse e-mail d''envoi :', False);
  MailPage.Add('Mot de passe d''application :', True);
  MailPage.Values[1] := '587';

  WaPage := CreateInputQueryPage(MailPage.ID, CustomMessage('WaTitle'), CustomMessage('WaDescription'),
    'Fournisseur : greenapi (compte WhatsApp relié par QR code), meta (API officielle) ou simulated (aucun envoi).');
  WaPage.Add('Fournisseur WhatsApp :', False);
  WaPage.Add('Indicatif par défaut (237 = Cameroun) :', False);
  WaPage.Add('GREEN-API — apiUrl :', False);
  WaPage.Add('GREEN-API — idInstance :', False);
  WaPage.Add('GREEN-API — apiTokenInstance :', True);
  WaPage.Values[0] := 'simulated';
  WaPage.Values[1] := '237';
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if PageID = ServerPage.ID then
    Result := IsServer
  else if (PageID = EnvPage.ID) then
    Result := not IsServer
  else if (PageID = PayPage.ID) or (PageID = MailPage.ID) or (PageID = WaPage.ID) then
    Result := (not IsServer) or (EnvPage.Values[0] <> '') or FileExists(ExpandConstant('{app}\.env'));
end;

procedure CurPageChanged(CurPageID: Integer);
var
  Silent: String;
  Raw: AnsiString;
begin
  if CurPageID = ActivationPage.ID then
  begin
    ShowInstallationCode;
    // Installation silencieuse : /CLE="chemin du fichier .lic" ou la clé elle-même.
    Silent := ExpandConstant('{param:CLE|}');
    if (KeyMemo.Text = '') and (Silent <> '') then
    begin
      if FileExists(Silent) and LoadStringFromFile(Silent, Raw) then
        KeyMemo.Text := String(Raw)
      else
        KeyMemo.Text := Silent;
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Message: String;
begin
  Result := True;
  if (CurPageID = ServerPage.ID) and (not IsServer) and (Trim(ServerPage.Values[0]) = '') then
  begin
    MsgBox('Indiquez l''adresse IP du serveur du pressing.', mbError, MB_OK);
    Result := False;
  end
  else if CurPageID = ActivationPage.ID then
  begin
    KeyValid := VerifyKey(Message);
    ResultLabel.Caption := Message;
    if not KeyValid then
    begin
      SuppressibleMsgBox('Clé d''activation refusée :' + #13#10 + #13#10 + Message, mbError, MB_OK, IDOK);
      Result := False;
    end;
  end
  else if (CurPageID = EnvPage.ID) and (EnvPage.Values[0] <> '') and (not FileExists(EnvPage.Values[0])) then
  begin
    MsgBox('Le fichier choisi est introuvable.', mbError, MB_OK);
    Result := False;
  end;
end;

procedure AddLine(var Lines: String; const Key, Value: String);
begin
  if Trim(Value) <> '' then
    Lines := Lines + Key + '=' + Trim(Value) + #13#10;
end;

procedure WriteServerConfiguration;
var
  Target, Lines: String;
begin
  Target := ExpandConstant('{app}\.env');
  if FileExists(Target) then
    Exit; // jamais écrasé : une mise à jour conserve la configuration
  if EnvPage.Values[0] <> '' then
  begin
    FileCopy(EnvPage.Values[0], Target, True);
    Exit;
  end;
  Lines := '# Configuration du serveur Pressing Éclat (setup). Modifiable dans Paramètres → Intégrations.' + #13#10;
  AddLine(Lines, 'PAYMENT_PROVIDERS', LowerCase(PayPage.Values[0]));
  AddLine(Lines, 'CAMERPAY_API_TOKEN', PayPage.Values[1]);
  AddLine(Lines, 'CAMERPAY_WEBHOOK_SECRET', PayPage.Values[2]);
  AddLine(Lines, 'SASPAY_ENVIRONMENT', LowerCase(PayPage.Values[3]));
  AddLine(Lines, 'SASPAY_API_KEY', PayPage.Values[4]);
  AddLine(Lines, 'SASPAY_PAYMENT_LINK_URL', PayPage.Values[5]);
  if Pos('simulated', LowerCase(PayPage.Values[0])) > 0 then
    AddLine(Lines, 'PAYMENT_SIMULATION_ENABLED', 'true');
  if Trim(MailPage.Values[0]) <> '' then
  begin
    AddLine(Lines, 'EMAIL_PROVIDER', 'smtp');
    AddLine(Lines, 'SMTP_HOST', MailPage.Values[0]);
    AddLine(Lines, 'SMTP_PORT', MailPage.Values[1]);
    AddLine(Lines, 'SMTP_USER', MailPage.Values[2]);
    AddLine(Lines, 'SMTP_APP_PASSWORD', MailPage.Values[3]);
  end;
  AddLine(Lines, 'WHATSAPP_PROVIDER', LowerCase(WaPage.Values[0]));
  AddLine(Lines, 'WHATSAPP_DEFAULT_COUNTRY_CODE', WaPage.Values[1]);
  AddLine(Lines, 'GREENAPI_API_URL', WaPage.Values[2]);
  AddLine(Lines, 'GREENAPI_ID_INSTANCE', WaPage.Values[3]);
  AddLine(Lines, 'GREENAPI_API_TOKEN', WaPage.Values[4]);
  SaveStringToFile(Target, AnsiString(UTF8Encode(Lines)), False);
end;

function RunPowerShellScript(const ScriptName, Arguments: String): Boolean;
var
  Script: String;
  Code: Integer;
begin
  Script := ExpandConstant('{app}\scripts\' + ScriptName);
  Result := False;
  if not FileExists(Script) then
    Exit;
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -ExecutionPolicy Bypass -File "' + Script + '" ' + Arguments,
    '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

procedure InstallEmbeddedPostgres;
var
  Script, Message: String;
begin
  if not IsServer then
    Exit;
  Script := ExpandConstant('{app}\scripts\init-postgres.ps1');
  if not FileExists(Script) then
    Exit;
  if not RunPowerShellScript('init-postgres.ps1', '-InstallDir "' + ExpandConstant('{app}') + '"') then
  begin
    Message := 'Le serveur PostgreSQL embarqué n''a pas pu être installé automatiquement.' + #13#10 + #13#10 +
      'Ouvrez PowerShell en administrateur, puis lancez :' + #13#10 +
      '"' + Script + '" -InstallDir "' + ExpandConstant('{app}') + '"' + #13#10 + #13#10 +
      'Tant que cette étape n''est pas terminée, l''application ne peut pas démarrer sur ce poste.';
    MsgBox(Message, mbError, MB_OK);
  end;
end;

procedure RemovePressingServices;
begin
  // Arrête et supprime d'abord les services de l'application, puis le service PostgreSQL.
  // Le dossier de données PostgreSQL (C:\ProgramData\PressingEclat\pgsql-data) n'est jamais supprimé ici.
  if FileExists(ExpandConstant('{app}\scripts\install-service.ps1')) then
    RunPowerShellScript('install-service.ps1', '-Desinstaller');
  if FileExists(ExpandConstant('{app}\scripts\remove-postgres.ps1')) then
    RunPowerShellScript('remove-postgres.ps1', '-InstallDir "' + ExpandConstant('{app}') + '"');
end;

procedure WriteStation;
var
  Target, Json: String;
begin
  Target := ExpandConstant('{localappdata}\PressingEclat\poste.json');
  if FileExists(Target) then
    Exit;
  ForceDirectories(ExtractFileDir(Target));
  if IsServer then
    Json := '{ "mode": "serveur", "host": "127.0.0.1", "port": 5180 }'
  else
    Json := '{ "mode": "client", "host": "' + Trim(ServerPage.Values[0]) + '", "port": ' + Trim(ServerPage.Values[1]) + ' }';
  SaveStringToFile(Target, AnsiString(Json), False);
end;

// Le Desktop (sans élévation) modifie les intégrations depuis Paramètres : l'API, lancée par l'utilisateur, doit
// pouvoir réécrire le .env et la licence. Droit « modification » pour le groupe Utilisateurs (SID S-1-5-32-545,
// indépendant de la langue de Windows) sur ces seuls fichiers, pas sur le dossier de l'application.
procedure GrantUserWrite(const FileName: String);
var
  Code: Integer;
begin
  if FileExists(FileName) then
    Exec(ExpandConstant('{sys}\icacls.exe'), '"' + FileName + '" /grant *S-1-5-32-545:M', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

procedure RunHidden(const FileName, Params: String);
var
  Code: Integer;
begin
  Exec(FileName, Params, '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

// Mise à jour par-dessus une installation : les services (PostgreSQL embarqué, API, site) et les processus lancés
// par le Desktop verrouillent pgsql\, api\ et web\. On les arrête AVANT la copie (sinon erreurs « Ignorer »).
// init-postgres.ps1 redémarre ensuite PostgreSQL ; l'API et le site sont relancés en fin d'installation.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Net, Kill: String;
begin
  Result := '';
  Net := ExpandConstant('{sys}\net.exe');
  Kill := ExpandConstant('{sys}\taskkill.exe');
  RunHidden(Net, 'stop PressingEclatWeb /y');
  RunHidden(Net, 'stop PressingEclatApi /y');
  RunHidden(Kill, '/F /T /IM Pressing.Web.exe');
  RunHidden(Kill, '/F /T /IM Pressing.Api.exe');
  RunHidden(Kill, '/F /T /IM ngrok.exe');
  RunHidden(Net, 'stop PressingEclatPostgres /y');
  Sleep(1500);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    // Clé d'activation vérifiée : enregistrée à côté de l'application (lue par l'API au démarrage).
    FileCopy(ExpandConstant('{tmp}\cle-activation.lic'), ExpandConstant('{app}\licence.lic'), False);
    if IsServer then
    begin
      // Le .env est écrit AVANT l'initialisation : le script PostgreSQL le complète avec la connexion.
      WriteServerConfiguration;
      InstallEmbeddedPostgres;
      GrantUserWrite(ExpandConstant('{app}\.env'));
      // Services de l'application s'ils existent (installés par install-service.ps1) ; sans effet sinon.
      RunHidden(ExpandConstant('{sys}\net.exe'), 'start PressingEclatApi');
      RunHidden(ExpandConstant('{sys}\net.exe'), 'start PressingEclatWeb');
    end;
    GrantUserWrite(ExpandConstant('{app}\licence.lic'));
    WriteStation;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Target: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    // Avant la suppression des fichiers : services de l'application puis service PostgreSQL.
    RemovePressingServices;
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    // Le .env et la licence ne sont pas supprimés. La base et les sauvegardes (%LOCALAPPDATA%\PressingEclat,
    // C:\ProgramData\PressingEclat) ne sont jamais touchées.
    Target := ExpandConstant('{app}\.env');
    if FileExists(Target) or FileExists(ExpandConstant('{app}\licence.lic')) then
      SuppressibleMsgBox(FmtMessage(CustomMessage('EnvKept'), [ExpandConstant('{app}')]), mbInformation, MB_OK, IDOK);
  end;
end;
