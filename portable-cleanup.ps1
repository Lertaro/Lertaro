param([ValidateSet('Prepare','Restore','Remove','Cleanup','CleanupMachine')][string]$Action,
      [string]$Root = $PSScriptRoot, [string]$Sessions = '')

# Compare the executable, never a directory prefix or a service display name.
function Test-LertaroCommand([string]$Command, [string]$Executable) {
    $command = $Command.Trim()
    if ($command -match '^"([^"]+)"(?:\s|$)') { return $Matches[1] -eq $Executable }
    return $command -eq $Executable -or $command.StartsWith($Executable + ' ', [StringComparison]::OrdinalIgnoreCase)
}

function Test-LertaroServiceHere([string]$Directory) {
    $image = [Microsoft.Win32.Registry]::GetValue(
        'HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\LertaroService', 'ImagePath', '')
    return Test-LertaroCommand $image (Join-Path $Directory 'Lertaro.Service.exe')
}

function Remove-LertaroUserEntries([string]$Directory) {
    $app = Join-Path $Directory 'Lertaro.App.exe'
    $run = 'Software\Microsoft\Windows\CurrentVersion\Run'
    $protocol = 'Software\Classes\lertaro'
    if (Test-LertaroCommand ([Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\$run", 'Lertaro', '')) $app) {
        $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($run, $true)
        try { $key.DeleteValue('Lertaro', $false) } finally { $key.Dispose() }
    }
    if (Test-LertaroCommand ([Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\$protocol\shell\open\command", '', '')) $app) {
        [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($protocol, $false)
    }
}

function Get-LertaroClients([string]$Directory) {
    foreach ($name in 'Lertaro.App','lff') {
        $exe = Join-Path $Directory "$name.exe"
        foreach ($p in [Diagnostics.Process]::GetProcessesByName($name)) {
            $keep = $false
            try {
                # Keep a handle through inspection and shutdown so a recycled PID cannot change the target.
                $null = $p.Handle
                if ($p.MainModule.FileName -ne $exe) { continue }
                if (!$p.HasExited) { $keep = $true; $p }
            } catch {
                if (!$p.HasExited) { throw }
            } finally { if (!$keep) { $p.Dispose() } }
        }
    }
}

function Get-LertaroOwnerSid($Process) {
    $instance = Get-CimInstance Win32_Process -Filter "ProcessId=$($Process.Id)"
    if ($Process.HasExited) { return }
    $owner = Invoke-CimMethod -InputObject $instance -MethodName GetOwnerSid
    if ($owner.ReturnValue -ne 0 -or !$owner.Sid) { throw "Cannot identify App PID $($Process.Id)." }
    return $owner.Sid
}

function Get-LertaroSessions($Clients) {
    $saved = @{}
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        foreach ($p in $Clients) {
            if ($p.HasExited -or $p.ProcessName -ne 'Lertaro.App' -or $p.SessionId -le 0) { continue }
            $sid = Get-LertaroOwnerSid $p
            if (!$sid) { continue }
            $hash = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($sid))
            $saved[[string]$p.SessionId] = [BitConverter]::ToString($hash).Replace('-', '').ToLowerInvariant()
        }
    } finally { $sha.Dispose() }
    return $saved
}

function Stop-LertaroClients($Clients) {
    foreach ($p in $Clients) {
        try {
            if ($p.HasExited) { continue }
            if ($p.CloseMainWindow() -and $p.WaitForExit(2000)) { continue }
            $p.Kill()
            if (!$p.WaitForExit(30000)) { throw "PID $($p.Id) did not exit." }
        } catch { if (!$p.HasExited) { throw } }
    }
}

function Remove-LertaroService {
    & (Join-Path ([Environment]::SystemDirectory) 'sc.exe') delete LertaroService | Out-Null
    if ($LASTEXITCODE -notin 0,1060,1072) { throw "Service removal failed ($LASTEXITCODE)." }
}

# A stopped service can still be releasing its image. Hook hosts use the same executable.
function Wait-LertaroServiceExit([string]$Directory) {
    $exe = Join-Path $Directory 'Lertaro.Service.exe'
    foreach ($p in Get-Process -Name Lertaro.Service -ErrorAction SilentlyContinue) {
        try {
            if ($p.Path -eq $exe -and !$p.WaitForExit(30000)) {
                throw "Service or Hook PID $($p.Id) did not exit."
            }
        } finally { $p.Dispose() }
    }
}

function Stop-LertaroDeployment([string]$Directory, [bool]$Upgrade) {
    $owned = Test-LertaroServiceHere $Directory
    $clients = @(Get-LertaroClients $Directory)
    try {
        if ($Upgrade -and $owned) {
            $saved = Get-LertaroSessions $clients
            # Setup retains this in memory until it is ready to restart the service.
            $pairs = foreach ($id in $saved.Keys) { "$id=$($saved[$id])" }
            Write-Output ('resume:' + ($pairs -join ','))
        }
        Stop-LertaroClients $clients
    } finally { foreach ($p in $clients) { $p.Dispose() } }

    if ($owned) {
        if (!(Test-LertaroServiceHere $Directory)) { throw 'The service registration changed during shutdown.' }
        $service = Get-Service -Name LertaroService
        try {
            if ($service.Status -notin 'Stopped','StopPending') { $service.Stop() }
            $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60))
        } finally { $service.Dispose() }
    }
    Wait-LertaroServiceExit $Directory
    if (!$Upgrade -and $owned -and (Test-LertaroServiceHere $Directory)) { Remove-LertaroService }
}

function New-LertaroRelaunchNote([string]$Pairs) {
    $saved = @{}
    foreach ($pair in $Pairs.Split(',')) {
        if ($pair -cnotmatch '^([1-9][0-9]*)=([a-f0-9]{64})$') { throw 'Invalid App session.' }
        $saved[$Matches[1]] = $Matches[2]
    }
    $current = [string][Diagnostics.Process]::GetCurrentProcess().SessionId
    $first = if ($saved.ContainsKey($current)) { $current } else { @($saved.Keys)[0] }
    return "{0}{1}{2}{1}v2:{3}" -f [DateTime]::UtcNow.Ticks, [char]9, $first, ($saved | ConvertTo-Json -Compress)
}

function Write-LertaroRelaunchNote([string]$Note) {
    # Use the service's existing one-shot format. Never overwrite a link or another update's note.
    $path = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'Lertaro\update-relaunch'
    $acl = [Security.AccessControl.FileSecurity]::new()
    $acl.SetSecurityDescriptorSddlForm('O:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)')
    $stream = [IO.FileStream]::new($path, [IO.FileMode]::CreateNew, [Security.AccessControl.FileSystemRights]::FullControl,
        [IO.FileShare]::None, 4096, [IO.FileOptions]::None, $acl)
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($Note)
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
}

function Restore-LertaroDeployment([string]$Directory, [string]$Pairs) {
    if (!(Test-LertaroServiceHere $Directory)) { throw 'The service registration changed during setup.' }
    $service = Get-Service -Name LertaroService
    try {
        if ($service.Status -eq 'StopPending') { $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60)) }
        if ($service.Status -ne 'Stopped') { throw 'The service is already running.' }
        try {
            if ($Pairs) { Write-LertaroRelaunchNote (New-LertaroRelaunchNote $Pairs) }
        } finally {
            $service.Start()
            $service.WaitForStatus('Running', [TimeSpan]::FromSeconds(60))
        }
    } finally { $service.Dispose() }
}

if ($MyInvocation.InvocationName -eq '.') { return }
$ErrorActionPreference = 'Stop'
$env:PSModulePath = Join-Path $PSHOME 'Modules'
$directory = [IO.Path]::GetFullPath($Root).TrimEnd('\')
switch ($Action) {
    'Prepare' { Stop-LertaroDeployment $directory $true }
    'Restore' {
        Restore-LertaroDeployment $directory $Sessions
        if ($Sessions -match ('(^|,)' + [Diagnostics.Process]::GetCurrentProcess().SessionId + '=')) { exit 10 }
    }
    'Remove' {
        Stop-LertaroDeployment $directory $false
        Remove-LertaroUserEntries $directory
    }
    'CleanupMachine' { Stop-LertaroDeployment $PSScriptRoot $false }
    'Cleanup' {
        $principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
        if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
            Stop-LertaroDeployment $PSScriptRoot $false
        } else {
            # The UAC prompt may have been answered by another account. Only the parent owns HKCU.
            $arguments = '-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + $PSCommandPath + '" -Action CleanupMachine'
            $child = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList $arguments -Verb RunAs -Wait -PassThru -WindowStyle Hidden
            if ($child.ExitCode -ne 0) { exit $child.ExitCode }
        }
        Remove-LertaroUserEntries $PSScriptRoot
    }
    default { throw 'Missing maintenance action.' }
}
