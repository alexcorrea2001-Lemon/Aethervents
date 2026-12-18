; Instalador de Aethervents (Inno Setup 6). Lo compila la CI:
;   ISCC /DAppVersion=0.1.0 /DSourceDir=<out\Aethervents> /DDepsDir=<out\deps> installers\Aethervents.iss
; SourceDir: carpetas Aplicacion y Servicio publicadas. DepsDir: PawnIO_setup.exe y la carpeta OpenRGB.
; Diseño: docs/Development/instalador.md

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\out\Aethervents"
#endif
#ifndef DepsDir
  #define DepsDir "..\out\deps"
#endif

#define ServiceName "Aethervents"
#define AppExe "Aethervents.exe"

[Setup]
AppId={{6B0D6C2E-6E1F-4B8B-9C3A-AE7E5E2B1F07}
AppName=Aethervents
AppVersion={#AppVersion}
AppVerName=Aethervents {#AppVersion}
AppPublisher=Aethervents
AppCopyright=GPL-3.0
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\Aethervents
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\out\installer
OutputBaseFilename=Aethervents-Setup-{#AppVersion}
SetupIconFile=..\assets\Icons\aethervents_icon.ico
UninstallDisplayIcon={app}\Aplicacion\{#AppExe}
UninstallDisplayName=Aethervents
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UsedUserAreasWarning=no
; Windows 11
MinVersion=10.0.22000
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
CloseApplications=force
RestartApplications=no

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Messages]
es.WelcomeLabel2=Aethervents reúne en un solo programa el control de los ventiladores, las luces RGB y la vigilancia del hardware.%n%nEs gratuito y de código abierto (GPL-3.0).%n%nNo toca nada por su cuenta: los ventiladores siguen en manos de la BIOS hasta que tú los configures en la aplicación.
es.FinishedLabel=Aethervents está instalado y su servicio está en marcha. Lo encontrarás en el menú Inicio y en la bandeja, junto al reloj.

[Types]
Name: "full"; Description: "Completa (recomendada)"
Name: "custom"; Description: "Personalizada"; Flags: iscustom

[Components]
Name: "main"; Description: "Aethervents: aplicación y servicio"; Types: full custom; Flags: fixed
Name: "pawnio"; Description: "PawnIO: driver para leer y controlar los ventiladores y las sondas de la placa"; Types: full; Check: not PawnIOInstalled
Name: "openrgb"; Description: "OpenRGB 1.1: necesario para las luces RGB"; Types: full

[Tasks]
Name: "startup"; Description: "Abrir Aethervents en la bandeja al iniciar Windows"
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; Flags: unchecked

[Dirs]
Name: "{commonappdata}\Aethervents"

[Files]
Source: "{#SourceDir}\Aplicacion\*"; DestDir: "{app}\Aplicacion"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: main
Source: "{#SourceDir}\Servicio\*"; DestDir: "{app}\Servicio"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: main
Source: "{#DepsDir}\OpenRGB\*"; DestDir: "{app}\OpenRGB"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: openrgb
Source: "{#DepsDir}\PawnIO_setup.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Components: pawnio
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Aethervents"; Filename: "{app}\Aplicacion\{#AppExe}"
Name: "{autodesktop}\Aethervents"; Filename: "{app}\Aplicacion\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Aethervents"; ValueData: """{app}\Aplicacion\{#AppExe}"" --bandeja"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\Aplicacion\{#AppExe}"; Description: "Abrir Aethervents"; Flags: postinstall nowait skipifsilent runasoriginaluser
; Al actualizar desde la app (instalación silenciosa), se vuelve a abrir sola.
Filename: "{app}\Aplicacion\{#AppExe}"; Flags: nowait runasoriginaluser; Check: WizardSilent

[Code]
var
  CompatPage: TOutputMsgWizardPage;
  OthersPage: TOutputMsgWizardPage;
  OthersFound: String;
  ProcessList: String;
  ServiceProblem: String;

function PawnIOInstalled: Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\PawnIO');
end;

{ Ejecuta un comando y devuelve lo que escribe en pantalla. }
function Capture(const Command: String): String;
var
  OutFile: String;
  Output: AnsiString;
  Code: Integer;
begin
  Result := '';
  OutFile := ExpandConstant('{tmp}\salida.txt');
  DeleteFile(OutFile);
  // Command empieza por la carpeta del sistema: el programa nunca se busca en la carpeta actual (Descargas).
  if Exec(ExpandConstant('{cmd}'), '/C ' + ExpandConstant(Command) + ' > "' + OutFile + '" 2>&1', ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code) then
    if LoadStringFromFile(OutFile, Output) then
      Result := String(Output);
end;

function ServiceExists: Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\{#ServiceName}');
end;

function ServiceRunning: Boolean;
begin
  Result := Pos('RUNNING', Capture('{sys}\sc.exe query {#ServiceName}')) > 0;
end;

function ServiceStopped: Boolean;
var
  Text: String;
begin
  Text := Capture('{sys}\sc.exe query {#ServiceName}');
  Result := (Pos('STOPPED', Text) > 0) or (Pos('1060', Text) > 0);
end;

procedure RunHidden(const FileName, Params: String);
var
  Code: Integer;
begin
  Exec(FileName, Params, ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code);
end;

{ Para el servicio (al pararse devuelve los ventiladores a la BIOS) y cierra la aplicación. }
procedure StopAethervents;
var
  I: Integer;
begin
  RunHidden(ExpandConstant('{sys}\taskkill.exe'), '/IM {#AppExe} /F');
  if ServiceExists then
  begin
    RunHidden(ExpandConstant('{sys}\sc.exe'), 'stop {#ServiceName}');
    for I := 1 to 30 do
    begin
      if ServiceStopped then
        Break;
      Sleep(500);
    end;
  end;
end;

{ Programas que compiten por el mismo hardware. Solo se avisa. }
procedure Check(const Process, Name: String);
begin
  if Pos(Process, ProcessList) > 0 then
    OthersFound := OthersFound + '  • ' + Name + #13#10;
end;

procedure FindOtherPrograms;
begin
  OthersFound := '';
  ProcessList := Lowercase(Capture('{sys}\tasklist.exe /FO CSV /NH'));
  Check('"fancontrol.exe"', 'Fan Control');
  Check('"openrgb.exe"', 'OpenRGB (Aethervents se conectará a él)');
  Check('"armourycrate', 'Armoury Crate');
  Check('"lightingservice.exe"', 'Armoury Crate (servicio de luces)');
  Check('"rgbfusion', 'RGB Fusion');
  Check('"gigabytecontrolcenter', 'Gigabyte Control Center');
  Check('"gcc.exe"', 'Gigabyte Control Center');
  Check('"icue.exe"', 'Corsair iCUE');
  Check('"hwinfo64.exe"', 'HWiNFO');
end;

procedure InitializeWizard;
begin
  CompatPage := CreateOutputMsgPage(wpLicense,
    'Compatibilidad y permisos', 'Lee esto antes de seguir.',
    'Hardware probado: ASUS TUF GAMING B660-PLUS WIFI D4, NVIDIA GeForce RTX 3070 y la refrigeración líquida MSI MAG CoreLiquid P240. ' +
    'El resto de equipos debería funcionar, pero no está probado.' + #13#10#13#10 +
    'Aethervents instala un servicio de Windows que lee los sensores y, cuando tú lo pidas, controla los ventiladores y las luces. ' +
    'Necesita permisos de administrador para hablar con el hardware. Las bombas de refrigeración líquida nunca se controlan, solo se vigilan.' + #13#10#13#10 +
    'Para leer los ventiladores y las sondas de la placa hace falta el driver PawnIO (de código abierto, el mismo que usan Fan Control y OpenRGB). ' +
    'Si ya lo tienes, se reutiliza.' + #13#10#13#10 +
    'Algunos anticheats de juegos pueden quejarse de los drivers que acceden al hardware. Si un juego no arranca, cierra Aethervents y prueba de nuevo.');
  FindOtherPrograms;
  OthersPage := CreateOutputMsgPage(wpSelectTasks,
    'Otros programas abiertos', 'Pueden pelearse con Aethervents por el mismo hardware.',
    'Estos programas están abiertos ahora:' + #13#10#13#10 + OthersFound + #13#10 +
    'Si controlan los ventiladores o las luces, los cambios de uno pisan los del otro y verás parpadeos o velocidades que suben y bajan. ' +
    'Te recomendamos cerrarlos (y quitarlos del inicio de Windows) antes de usar Aethervents. Puedes seguir igualmente.');
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = OthersPage.ID) and (OthersFound = '');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopAethervents;
  Result := '';
end;

procedure InstallPawnIO;
var
  Code: Integer;
begin
  WizardForm.StatusLabel.Caption := 'Instalando el driver PawnIO...';
  if not Exec(ExpandConstant('{tmp}\PawnIO_setup.exe'), '-install -silent', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Code := -1;
  { 3010: instalado, pide reiniciar. }
  if (Code <> 0) and (Code <> 3010) then
    MsgBox('No se pudo instalar PawnIO (código ' + IntToStr(Code) + '). Aethervents funcionará, pero sin los ventiladores ni las sondas de la placa. ' +
      'Puedes instalarlo más tarde desde pawnio.eu.', mbError, MB_OK);
end;

procedure InstallService;
var
  ExePath: String;
  I: Integer;
begin
  WizardForm.StatusLabel.Caption := 'Dando de alta el servicio de Aethervents...';
  ExePath := ExpandConstant('{app}\Servicio\Aethervents.Service.exe');
  if ServiceExists then
    RunHidden(ExpandConstant('{sys}\sc.exe'), 'config {#ServiceName} binPath= "\"' + ExePath + '\"" start= auto')
  else
    RunHidden(ExpandConstant('{sys}\sc.exe'), 'create {#ServiceName} binPath= "\"' + ExePath + '\"" start= auto DisplayName= "Aethervents"');
  RunHidden(ExpandConstant('{sys}\sc.exe'), 'description {#ServiceName} "Lee los sensores y controla los ventiladores y las luces para Aethervents."');
  RunHidden(ExpandConstant('{sys}\sc.exe'), 'failure {#ServiceName} reset= 86400 actions= restart/5000/restart/5000/restart/60000');
  { Que también se reinicie si se cierra a la fuerza (por ejemplo, desde el Administrador de tareas). }
  RunHidden(ExpandConstant('{sys}\sc.exe'), 'failureflag {#ServiceName} 1');
  RunHidden(ExpandConstant('{sys}\sc.exe'), 'start {#ServiceName}');

  { Comprobación final: el servicio tiene que quedar en marcha. }
  WizardForm.StatusLabel.Caption := 'Comprobando que el servicio arranca...';
  ServiceProblem := 'El servicio de Aethervents no ha arrancado.';
  for I := 1 to 30 do
  begin
    if ServiceRunning then
    begin
      ServiceProblem := '';
      Break;
    end;
    Sleep(500);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsComponentSelected('pawnio') then
      InstallPawnIO;
    InstallService;
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and (ServiceProblem <> '') then
    WizardForm.FinishedLabel.Caption := ServiceProblem + ' La aplicación se instalará igualmente, pero no mostrará datos hasta que el servicio funcione. ' +
      'Reinicia el equipo; si sigue igual, abre «Servicios» de Windows, busca «Aethervents» y pulsa Iniciar. ' +
      'Los ventiladores siguen en manos de la BIOS.';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    StopAethervents;
    RunHidden(ExpandConstant('{sys}\sc.exe'), 'delete {#ServiceName}');
  end;
  if CurUninstallStep = usPostUninstall then
  begin
    if MsgBox('¿Borrar también tus ajustes y registros de Aethervents (curvas, nombres de sensores, luces)?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{commonappdata}\Aethervents'), True, True, True);
      DelTree(ExpandConstant('{userappdata}\Aethervents'), True, True, True);
    end;
    MsgBox('El driver PawnIO no se ha quitado, porque puede usarlo otro programa (Fan Control, OpenRGB...). ' +
      'Si no lo necesitas, quítalo desde Configuración > Aplicaciones.', mbInformation, MB_OK);
  end;
end;
