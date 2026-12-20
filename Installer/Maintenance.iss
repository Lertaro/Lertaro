; Both Setup and Uninstall carry their own copy. Never run a script from the target directory as admin.
[Code]
var
  ResumeService, RestoredCurrentSession: Boolean;
  SavedSessions: String;

function RunMaintenance(const Action: String): Boolean;
var
  Script, Params, Line: String;
  Output: TExecOutput;
  Code, I: Integer;
begin
  Result := False;
  Script := ExpandConstant('{tmp}\LertaroMaintenance.ps1');
  if not FileExists(Script) then
  begin
    Line := '';
#sub AppendMaintenanceLine
    Line := Line + '{#StringChange(FileRead(Handle), "'", "''")}' + #13#10;
#endsub
#define Handle
#for {Handle = FileOpen(SourcePath + "..\portable-cleanup.ps1"); !FileEof(Handle); 0} AppendMaintenanceLine
#expr FileClose(Handle)
    if not SaveStringToFile(Script, AnsiString(Line), False) then Exit;
  end;

  Params := '-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' +
    Script + '" -Action ' + Action + ' -Root "' + ExpandConstant('{app}\.') + '"';
  if (Action = 'Restore') and (SavedSessions <> '') then
    Params := Params + ' -Sessions "' + SavedSessions + '"';
  if not ExecAndCaptureOutput(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    Params, '', SW_HIDE, ewWaitUntilTerminated, Code, Output) then Exit;
  for I := 0 to GetArrayLength(Output.StdErr) - 1 do Log(Output.StdErr[I]);
  if Action = 'Prepare' then
    for I := 0 to GetArrayLength(Output.StdOut) - 1 do
      if Pos('resume:', Output.StdOut[I]) = 1 then
      begin
        SavedSessions := Copy(Output.StdOut[I], 8, MaxInt);
        ResumeService := True;
      end;
  RestoredCurrentSession := (Action = 'Restore') and (Code = 10);
  Result := (Code = 0) or RestoredCurrentSession;
end;

function OfferLaunch: Boolean;
begin
  Result := not RestoredCurrentSession;
end;

procedure ResumeAfterSetup;
begin
  if not ResumeService then Exit;
  ResumeService := False;
  if not RunMaintenance('Restore') then
    SuppressibleMsgBox(CustomMessage('RestoreFailed'), mbError, MB_OK, IDOK);
end;

procedure DeinitializeSetup;
begin
  // Also restart the previous installation after a cancelled or rolled-back upgrade.
  ResumeAfterSetup;
end;
