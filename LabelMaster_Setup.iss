#ifndef AppVersion
  #define AppVersion "1.3.5"
#endif

[Setup]
AppId={{8E9A7B2C-4F1D-4A3E-9C6B-2D5E8F1A3C7B}}
AppName=LabelMaster
AppVersion={#AppVersion}
AppPublisher=ENDREAM Inc.
DefaultDirName={autopf}\LabelMaster
DefaultGroupName=LabelMaster
PrivilegesRequired=admin
OutputDir=bin
OutputBaseFilename=LabelMaster_Setup_v{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupIconFile=labelmaster_Icon.ico
UninstallDisplayIcon={app}\LabelMaster.exe
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "chinesesimplified"; MessagesFile: "Packaging\InnoLanguages\ChineseSimplified.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "indonesian"; MessagesFile: "Packaging\InnoLanguages\Indonesian.isl"
Name: "portuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "vietnamese"; MessagesFile: "Packaging\InnoLanguages\Vietnamese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; 구버전 설치에 남아있던 외부 Lang 폴더 자동 정리 (다국어 리소스 EXE 내부 통합)
Type: filesandordirs; Name: "{app}\Lang"

[Files]
Source: "bin\LabelMaster\*"; DestDir: "{app}"; Excludes: "사용자_매뉴얼.pdf,샘플_상품라벨_출력목록.xlsx,User_Manual_EN.html,Sample_Product_Labels.xlsx"; Flags: ignoreversion recursesubdirs createallsubdirs
; 한국어 설치 시 한국어 매뉴얼 및 엑셀 샘플 배포
Source: "사용자_매뉴얼.pdf"; DestDir: "{app}"; Languages: korean; Flags: ignoreversion
Source: "샘플_상품라벨_출력목록.xlsx"; DestDir: "{app}"; Languages: korean; Flags: ignoreversion
; 해외 언어 설치 시 영문 매뉴얼 및 엑셀 샘플 배포
Source: "User_Manual_EN.html"; DestDir: "{app}"; Languages: not korean; Flags: ignoreversion
Source: "Sample_Product_Labels.xlsx"; DestDir: "{app}"; Languages: not korean; Flags: ignoreversion

[Icons]
Name: "{group}\LabelMaster"; Filename: "{app}\LabelMaster.exe"
Name: "{group}\사용자 매뉴얼 (PDF)"; Filename: "{app}\사용자_매뉴얼.pdf"; Languages: korean
Name: "{group}\엑셀 샘플 파일"; Filename: "{app}\샘플_상품라벨_출력목록.xlsx"; Languages: korean
Name: "{group}\User Manual"; Filename: "{app}\User_Manual_EN.html"; Languages: not korean
Name: "{group}\Excel Sample File"; Filename: "{app}\Sample_Product_Labels.xlsx"; Languages: not korean
Name: "{group}\{cm:UninstallProgram,LabelMaster}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\LabelMaster"; Filename: "{app}\LabelMaster.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\LabelMaster.exe"; Description: "{cm:LaunchProgram,LabelMaster}"; Flags: nowait postinstall skipifsilent

[CustomMessages]
english.MaintTitle=Modify, Update, or Remove LabelMaster
english.MaintSubTitle=LabelMaster is already installed on this computer.
english.MaintDesc=Installed version: %1%n%nPlease choose how you would like to proceed:
english.MaintUpdateOption=Update or Reinstall LabelMaster
english.MaintRemoveOption=Uninstall (Remove) LabelMaster

korean.MaintTitle=LabelMaster 업데이트 또는 제거
korean.MaintSubTitle=이 컴퓨터에 LabelMaster가 이미 설치되어 있습니다.
korean.MaintDesc=현재 설치된 버전: %1%n%n진행할 작업을 선택해 주세요:
korean.MaintUpdateOption=최신 버전으로 업데이트 / 다시 설치
korean.MaintRemoveOption=기존 프로그램 제거 (삭제)

japanese.MaintTitle=LabelMaster の更新または削除
japanese.MaintSubTitle=このコンピューターには既に LabelMaster がインストールされています。
japanese.MaintDesc=インストール済みバージョン: %1%n%n実行する操作を選択してください:
japanese.MaintUpdateOption=最新バージョンに更新 / 再インストール
japanese.MaintRemoveOption=プログラムをアンインストール (削除)

chinesesimplified.MaintTitle=更新或卸载 LabelMaster
chinesesimplified.MaintSubTitle=此计算机上已安装 LabelMaster。
chinesesimplified.MaintDesc=当前已安装版本: %1%n%n请选择要执行的操作:
chinesesimplified.MaintUpdateOption=更新或重新安装 LabelMaster
chinesesimplified.MaintRemoveOption=卸载 (删除) LabelMaster

german.MaintTitle=LabelMaster aktualisieren oder entfernen
german.MaintSubTitle=LabelMaster ist bereits auf diesem Computer installiert.
german.MaintDesc=Installierte Version: %1%n%nBitte wählen Sie die gewünschte Aktion aus:
german.MaintUpdateOption=LabelMaster aktualisieren oder neu installieren
german.MaintRemoveOption=LabelMaster deinstallieren (entfernen)

spanish.MaintTitle=Actualizar o desinstalar LabelMaster
spanish.MaintSubTitle=LabelMaster ya está instalado en este equipo.
spanish.MaintDesc=Versión instalada: %1%n%nSeleccione cómo desea continuar:
spanish.MaintUpdateOption=Actualizar o reinstalar LabelMaster
spanish.MaintRemoveOption=Desinstalar (eliminar) LabelMaster

french.MaintTitle=Mettre à jour ou supprimer LabelMaster
french.MaintSubTitle=LabelMaster est déjà installé sur cet ordinateur.
french.MaintDesc=Version installée : %1%n%nVeuillez choisir l'action souhaitée :
french.MaintUpdateOption=Mettre à jour ou réinstaller LabelMaster
french.MaintRemoveOption=Désinstaller (supprimer) LabelMaster

indonesian.MaintTitle=Perbarui atau Hapus LabelMaster
indonesian.MaintSubTitle=LabelMaster sudah terinstal di komputer ini.
indonesian.MaintDesc=Versi terinstal: %1%n%nSilakan pilih tindakan yang diinginkan:
indonesian.MaintUpdateOption=Perbarui atau Instal Ulang LabelMaster
indonesian.MaintRemoveOption=Hapus Instalasi (Uninstall) LabelMaster

portuguese.MaintTitle=Atualizar ou remover o LabelMaster
portuguese.MaintSubTitle=O LabelMaster já está instalado neste computador.
portuguese.MaintDesc=Versão instalada: %1%n%nEscolha como deseja prosseguir:
portuguese.MaintUpdateOption=Atualizar ou reinstalar o LabelMaster
portuguese.MaintRemoveOption=Desinstalar (remover) o LabelMaster

russian.MaintTitle=Обновление или удаление LabelMaster
russian.MaintSubTitle=LabelMaster уже установлен на этом компьютере.
russian.MaintDesc=Установленная версия: %1%n%nВыберите дальнейшее действие:
russian.MaintUpdateOption=Обновить или переустановить LabelMaster
russian.MaintRemoveOption=Удалить LabelMaster

vietnamese.MaintTitle=Cập nhật hoặc gỡ cài đặt LabelMaster
vietnamese.MaintSubTitle=LabelMaster đã được cài đặt trên máy tính này.
vietnamese.MaintDesc=Phiên bản đã cài đặt: %1%n%nVui lòng chọn thao tác muốn thực hiện:
vietnamese.MaintUpdateOption=Cập nhật hoặc cài đặt lại LabelMaster
vietnamese.MaintRemoveOption=Gỡ cài đặt (Xóa) LabelMaster

[Code]
var
  MaintenancePage: TInputOptionWizardPage;
  ExistingUninstallExe: String;
  UninstallLaunched: Boolean;

function GetUninstallKeyPath(): String;
begin
  Result := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + ExpandConstant('{#SetupSetting("AppId")}') + '_is1';
end;

function TryReadInstallFromRoot(const RootKey: Integer; const SubKey: String; var UninstallExe, InstalledVersion: String): Boolean;
begin
  Result := False;
  if RegQueryStringValue(RootKey, SubKey, 'UninstallString', UninstallExe) then
  begin
    if (UninstallExe <> '') and FileExists(RemoveQuotes(UninstallExe)) then
    begin
      if not RegQueryStringValue(RootKey, SubKey, 'DisplayVersion', InstalledVersion) then
        InstalledVersion := '';
      Result := True;
    end;
  end;
end;

function GetExistingInstallInfo(var UninstallExe, InstalledVersion: String): Boolean;
var
  SubKey: String;
begin
  SubKey := GetUninstallKeyPath();
  Result := TryReadInstallFromRoot(HKLM, SubKey, UninstallExe, InstalledVersion);
  if (not Result) and IsWin64 then
    Result := TryReadInstallFromRoot(HKLM64, SubKey, UninstallExe, InstalledVersion);
  if not Result then
    Result := TryReadInstallFromRoot(HKCU, SubKey, UninstallExe, InstalledVersion);
end;

procedure InitializeWizard();
var
  InstalledVersion: String;
begin
  UninstallLaunched := False;
  ExistingUninstallExe := '';
  if GetExistingInstallInfo(ExistingUninstallExe, InstalledVersion) then
  begin
    if InstalledVersion = '' then
      InstalledVersion := '-';
    MaintenancePage := CreateInputOptionPage(
      wpWelcome,
      CustomMessage('MaintTitle'),
      CustomMessage('MaintSubTitle'),
      FmtMessage(CustomMessage('MaintDesc'), [InstalledVersion]),
      True,
      False
    );
    MaintenancePage.Add(CustomMessage('MaintUpdateOption'));
    MaintenancePage.Add(CustomMessage('MaintRemoveOption'));
    MaintenancePage.SelectedValueIndex := 0;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  ResultCode: Integer;
begin
  Result := True;
  if (MaintenancePage <> nil) and (CurPageID = MaintenancePage.ID) then
  begin
    if MaintenancePage.SelectedValueIndex = 1 then
    begin
      Exec(RemoveQuotes(ExistingUninstallExe), '', '', SW_SHOW, ewWaitUntilTerminated, ResultCode);
      UninstallLaunched := True;
      WizardForm.Close;
      Result := False;
    end;
  end;
end;

procedure CancelButtonClick(CurPageID: Integer; var Cancel, Confirm: Boolean);
begin
  if UninstallLaunched then
  begin
    Confirm := False;
    Cancel := True;
  end;
end;
