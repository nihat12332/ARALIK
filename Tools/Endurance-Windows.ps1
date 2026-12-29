param([Parameter(Mandatory=$true)][string]$Game,[Parameter(Mandatory=$true)][string]$Results)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Game).Path
$resultsRoot = [IO.Path]::GetFullPath($Results)
[IO.Directory]::CreateDirectory($resultsRoot) | Out-Null
$owned = [System.Collections.Generic.List[Diagnostics.Process]]::new()
$nv = (Get-Command nvidia-smi -ErrorAction SilentlyContinue).Source
function Start-Player([string]$Label, [string[]]$Flags) {
    $folder = Join-Path $resultsRoot $Label
    if (Test-Path $folder) { throw "Rapor zaten var: $folder" }
    [IO.Directory]::CreateDirectory($folder) | Out-Null
    $argv = @('-screen-fullscreen','0','-screen-width','1920','-screen-height','1080','-force-d3d11','-testrun','-lang','tr','-name',$Label,'-logFile',(Join-Path $folder 'player.log'),'-out',$folder,'-preset','3') + $Flags
    $psi = [Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $exe
    $psi.WorkingDirectory = Split-Path -Parent $exe
    $psi.UseShellExecute = $false
    $psi.Arguments = (($argv | ForEach-Object { '"' + $_ + '"' }) -join ' ')
    $proc = [Diagnostics.Process]::Start($psi)
    $owned.Add($proc)
    return $proc
}
function Sample([Diagnostics.Process]$Proc,[string]$Label,[int]$Limit) {
    $folder = Join-Path $resultsRoot $Label
    $log = Join-Path $folder 'outside.csv'
    'elapsed_s,process_cpu_pct,private_mb,working_set_mb,system_gpu_pct,board_draw_w,temp_c,adapter_vram_mb,process_vram_mb,process_shared_gpu_mb' | Set-Content $log -Encoding ASCII
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $then = 0.0
    $prev = 0.0
    while (-not $Proc.HasExited) {
        if($timer.Elapsed.TotalSeconds -gt $Limit) { throw "Watchdog: $Label" }
        $Proc.Refresh()
        $sec = $timer.Elapsed.TotalSeconds
        $cpu = $Proc.TotalProcessorTime.TotalSeconds
        $load = if ($sec -gt $then) { [Math]::Round(100*($cpu-$prev)/[Math]::Max(0.001,($sec-$then)) / [Environment]::ProcessorCount,2) } else { 0 }
        $prev=$cpu
        $then=$sec
        $gpu = @('','','','')
        if ($nv) {
            try {
                $line = @(& $nv '--query-gpu=utilization.gpu,power.draw,temperature.gpu,memory.used' '--format=csv,noheader,nounits' 2>$null)[0]
                if($line){ $gpu = $line -split ',\s*' }
            } catch {}
        }
        $vram=''
        $shared=''
        try {
            $mem = @(Get-CimInstance -ClassName Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory -Filter ("Name LIKE 'pid_"+$Proc.Id+"_%'") -ErrorAction Stop | Where-Object { $_.Name -match ('^pid_'+$Proc.Id+'_') })
            if ($mem.Count -gt 0) {
                $vram = [math]::Round(($mem | Measure-Object DedicatedUsage -Sum).Sum / 1MB)
                $shared = [math]::Round(($mem | Measure-Object SharedUsage -Sum).Sum / 1MB)
            }
        } catch {}
        $row = @([int]$sec,$load,[math]::Round($Proc.PrivateMemorySize64/1MB),[math]::Round($Proc.WorkingSet64/1MB)) + $gpu + @($vram,$shared)
        [IO.File]::AppendAllText($log,(($row | ForEach-Object { [Convert]::ToString($_,[Globalization.CultureInfo]::InvariantCulture) }) -join ',')+"`r`n")
        if($Proc.WaitForExit(9000)) { break }
    }
    $Proc.WaitForExit()
    $test = Join-Path $folder ("test_"+$Label+".log")
    $ok = $Proc.ExitCode -eq 0 -and (Test-Path $test) -and (Select-String -LiteralPath $test -Pattern 'RESULT PASSED errors 0' -Quiet)
    if(-not $ok) { throw "Test tamamlanamadı: $Label, exit=$($Proc.ExitCode)" }
}
$status = Join-Path $resultsRoot 'STATUS.txt'
try {
    foreach($limit in @(0,60)) {
        $label = "menu_$limit"
        "Çalışıyor: $label" | Set-Content $status -Encoding UTF8
        $proc = Start-Player $label @('-soak','1.25','-soakmode','menu','-fpscap',"$limit")
        Sample $proc $label 240
    }
    'Çalışıyor: solo, 60 dakika' | Set-Content $status -Encoding UTF8
    $single = Start-Player 'solo60' @('-soak','60','-soakmode','cycle','-leg','350','-level','1','-difficulty','1','-fpscap','60')
    Sample $single 'solo60' 4050
    'Çalışıyor: co-op, 60 dakika' | Set-Content $status -Encoding UTF8
    $flags = @('-loopback','-norelay','-nobackdrop','-players','2','-netsoak','60','-soaklog','-fpscap','60','-leg','440','-seed','1987')
    $server = Start-Player 'coop60host' (@('-host','1','-level','1','-port','30781') + $flags)
    $hostlog = Join-Path $resultsRoot 'coop60host/test_coop60host.log'
    $port = ''
    for($i=0;$i -lt 100;$i++) {
        if(Test-Path $hostlog){
            $match = [regex]::Match([string](Get-Content -Raw $hostlog),'hosting on port (\d+)')
            if($match.Success){$port = $match.Groups[1].Value;break}
        }
        Start-Sleep -Milliseconds 300
    }
    if(-not $port){ throw 'Kurucu başlamadı' }
    $client = Start-Player 'coop60guest' (@('-join',"127.0.0.1:$port",'-netlag','40','-netloss','2','-batchmode','-nographics') + $flags)
    Sample $server 'coop60host' 4000
    if(-not $client.WaitForExit(70000) -or $client.ExitCode -ne 0){throw 'İstemci başarısız'}
    if(-not (Select-String -LiteralPath (Join-Path $resultsRoot 'coop60guest/test_coop60guest.log') -Pattern 'RESULT PASSED errors 0' -Quiet)){throw 'İstemci sonuç satırı eksik'}
    'TAMAMLANDI. Süre ve eşitleme kayıtları ayrı incelenmeli.' | Set-Content $status -Encoding UTF8
} catch {
    ('DURDU: '+$_.Exception.Message) | Set-Content $status -Encoding UTF8
    exit 1
} finally {
    foreach($child in $owned) {
        if(-not $child.HasExited){$child.Kill()}
        $child.Dispose()
    }
}
