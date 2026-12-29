param(
    [Parameter(Mandatory=$true)][string]$Game,
    [Parameter(Mandatory=$true)][string]$Results,
    [string]$AfterStatus
)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Game).Path
$root = [IO.Path]::GetFullPath($Results)
[IO.Directory]::CreateDirectory($root) | Out-Null
$owned = [Collections.Generic.List[Diagnostics.Process]]::new()
$journal = Join-Path $root 'run.txt'
$env:LANG = 'tr_TR.UTF-8'
function Note([string]$Body) {
    Add-Content -LiteralPath $journal -Value ((Get-Date -Format o)+' '+$Body) -Encoding UTF8
}
function Start-Case([string]$Name,[string[]]$Options) {
    $dir = Join-Path $root $Name
    if(Test-Path -LiteralPath $dir){ throw "Var olan test verileri korunuyor: $Name" }
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    $argsList = @('-force-d3d11','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-testrun','-lang','tr','-name',$Name,'-out',$dir,'-logFile',(Join-Path $dir 'player.log'),'-loopback','-norelay') + $Options
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $exe
    $info.WorkingDirectory = Split-Path -Parent $exe
    $info.UseShellExecute = $false
    $info.Arguments = (($argsList | ForEach-Object { '"'+$_+'"' }) -join ' ')
    $proc = [Diagnostics.Process]::Start($info)
    $owned.Add($proc)
    return $proc
}
function Observe([Diagnostics.Process]$Proc,[string]$Name,[int]$MaxSeconds) {
    $ok = $Proc.WaitForExit(1000*$MaxSeconds)
    $path = Join-Path (Join-Path $root $Name) ("test_"+$Name+'.log')
    $passed = $ok -and $Proc.ExitCode -eq 0 -and (Test-Path -LiteralPath $path) -and (Select-String -LiteralPath $path -Pattern 'RESULT PASSED errors 0' -Quiet)
    Note ("$Name passed="+$passed)
    if(-not $ok -and -not $Proc.HasExited){ $Proc.Kill(); $Proc.WaitForExit() }
    return $passed
}
try {
    if($AfterStatus){
        $until = [DateTime]::Now.AddHours(2)
        Note 'Sırada, dayanıklılık koşusunun bitmesi bekleniyor.'
        do {
            if(Test-Path -LiteralPath $AfterStatus){
                $state = (Get-Content -LiteralPath $AfterStatus -Raw -Encoding UTF8).Trim()
                if($state -match '^(TAMAMLANDI|DURDU)'){break}
            }
            if([DateTime]::Now -gt $until){throw 'Önceki test için süre doldu'}
            Start-Sleep -Seconds 5
        } while ($true)
    }
    Note 'Sekiz yuvalı yerel oturum başlıyor.'
    $common = @('-nobackdrop','-preset','1','-fpscap','45','-players','8','-netsoak','1.6','-leg','38','-soaklog','-seed','2412','-difficulty','2')
    $hostName = 'team8_host'
    $server = Start-Case $hostName (@('-host','1','-level','5','-port','30861','-checkdrift')+$common)
    $hostlog = Join-Path (Join-Path $root $hostName) ('test_'+$hostName+'.log')
    $port = ''
    for($read=0;$read -lt 150;$read++){
        if(Test-Path -LiteralPath $hostlog){
            $m = [regex]::Match([string](Get-Content -LiteralPath $hostlog -Raw),'hosting on port (\d+)')
            if($m.Success){ $port = $m.Groups[1].Value; break }
        }
        Start-Sleep -Milliseconds 250
    }
    if(-not $port){throw 'Sekizli kurucu hazır değil'}
    $clients = @{}
    for($i=1;$i -le 7;$i++) {
        $name = 'team8_'+$i
        $clients[$name] = Start-Case $name (@('-join',"127.0.0.1:$port",'-batchmode','-nographics','-netlag','45','-netloss','2')+$common)
        Start-Sleep -Milliseconds 300
    }
    $criteria = Observe $server $hostName 280
    foreach($entry in $clients.GetEnumerator()) {
        $pass = Observe $entry.Value $entry.Key 45
        $criteria = $criteria -and $pass
    }
    Note ("Sekizli süreç sonuçları="+$criteria)
    Note 'UI turu TR/EN başlıyor.'
    $ui = Start-Case 'ui_final' @('-uitour','tr+en','-preset','3','-fpscap','60')
    $uiOk = Observe $ui 'ui_final' 300
    $files = @(Get-ChildItem -LiteralPath (Join-Path $root 'ui_final') -Filter '*.jpg')
    Note ("UI sonucu="+$uiOk+"; JPG="+$files.Count)
    if(-not $criteria -or -not $uiOk){throw 'Süreç sonuçlarından en az biri başarılı değil. Günlükleri inceleyin.'}
    Note 'TAMAMLANDI'
} catch {
    Note ('DURDU: '+$_.Exception.Message)
    exit 1
} finally {
    foreach($proc in $owned) {
        if(-not $proc.HasExited){ $proc.Kill(); $proc.WaitForExit() }
        $proc.Dispose()
    }
}
