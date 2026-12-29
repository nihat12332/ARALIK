param([Parameter(Mandatory=$true)][string]$Results,[Parameter(Mandatory=$true)][string]$Report,[string]$ProjectReport,[switch]$Watch)
$ErrorActionPreference = 'Stop'
$baseline = Join-Path $PSScriptRoot 'PerformanceBaseline.tr.md'
$inv = [Globalization.CultureInfo]::InvariantCulture
function Number($v) {
    if ([string]::IsNullOrWhiteSpace([string]$v)) { return 0.0 }
    return [double]::Parse([string]$v,$inv)
}
function Write-Summary {
    $status = (Get-Content -Raw -Encoding UTF8 (Join-Path $Results 'STATUS.txt')).Trim()
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add([IO.File]::ReadAllText($baseline))
    $lines.Add('## Gerçek ölçüm durumu — '+(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))
    $lines.Add('')
    $lines.Add('Test dizisi: **'+$status+'**')
    foreach ($name in @('solo60','coop60host','coop60guest')) {
        $path = Join-Path (Join-Path $Results $name) ("soak_$name.csv")
        $log = Join-Path (Join-Path $Results $name) ("test_$name.log")
        $ext = Join-Path (Join-Path $Results $name) 'outside.csv'
        $lines.Add('')
        $lines.Add('### '+$name)
        $lines.Add('')
        if (-not (Test-Path $path)) { $lines.Add('Bu süreçten henüz örnek yok.'); continue }
        $entries = @(Import-Csv $path | Where-Object { $_.fps -and $_.s })
        if (-not $entries.Count) { $lines.Add('Başladı; ilk pencere henüz tamamlanmadı.'); continue }
        $osRows = @()
        if(Test-Path $ext){ $osRows = @(Import-Csv $ext | Where-Object { $_.elapsed_s -and $_.private_mb }) }
        $last = Number $entries[-1].s
        $ends = @()
        if(Test-Path $log){ $ends = @(Get-Content -Encoding UTF8 $log | Where-Object { $_ -match 'RESULT |SOAK end seconds |died: |round \d+ level' }) }
        $lines.Add('Son örnek: '+$last+' saniye. Süreç sonucu: '+(@($ends | Where-Object { $_ -match 'RESULT ' } | Select-Object -Last 1) -join '')+' (sonuç satırı yoksa tamamlanmamıştır).')
        $lines.Add('')
        $lines.Add('| dk (hedef) | gerçek s | sahne/kat | FPS / %1 düşük | CPU/GPU ms | draw / SetPass / üçgen | AI / fizik ms | nesne / ses kaynağı / yaratık | süreç özel MiB | CPU% / kart GPU% | süreç VRAM / paylaşılan MiB | kart °C / W | gelen / giden KiB |')
        $lines.Add('|---:|---:|---|---|---|---|---|---|---:|---|---|---|---|')
        foreach($minute in @(0,5,10,15,30,60)) {
            $target=60*$minute
            if($last -lt ($target-3)){continue}
            $r = $entries | Sort-Object { [math]::Abs((Number $_.s)-$target) } | Select-Object -First 1
            $objects = $entries | Where-Object { $_.objects -and [math]::Abs((Number $_.s)-(Number $r.s)) -lt 40 } | Sort-Object { [math]::Abs((Number $_.s)-(Number $r.s)) } | Select-Object -First 1
            $o = $osRows | Sort-Object { [math]::Abs((Number $_.elapsed_s)-(Number $r.s)) } | Select-Object -First 1
            $lines.Add("| $minute | $($r.s) | $($r.phase)/$($r.level) | $($r.fps) / $($r.low1) | $($r.cpu_ms) / $($r.gpu_ms) | $($r.draws) / $($r.setpass) / $($r.tris) | $($r.ai_ms) / $($r.phys_ms) | $($objects.objects) / $($objects.sources) / $($r.creatures) | $($o.private_mb) | $($o.process_cpu_pct) / $($o.system_gpu_pct) | $($o.process_vram_mb) / $($o.process_shared_gpu_mb) | $($o.temp_c) / $($o.board_draw_w) | $($r.kb_in) / $($r.kb_out) |")
        }
        $lines.Add('')
        $lines.Add('Kayıt sonu: '+(@($ends | Select-Object -Last 3) -join ' · '))
    }
    $destinations = @($Report)
    if($ProjectReport){ $destinations += $ProjectReport }
    foreach ($dst in $destinations) {
        $tmp = $dst+'.updating'
        [IO.File]::WriteAllText($tmp,($lines -join "`n")+"`n",[Text.UTF8Encoding]::new($false))
        if([IO.File]::Exists($dst)){ [IO.File]::Replace($tmp,$dst,$dst+'.prior'); [IO.File]::Delete($dst+'.prior') } else { [IO.File]::Move($tmp,$dst) }
    }
    return $status
}
$until=(Get-Date).AddHours(3)
do {
    $current=Write-Summary
    if(-not $Watch -or $current -match '^(TAMAMLANDI|DURDU)' -or (Get-Date) -gt $until){break}
    Start-Sleep -Seconds 45
} while ($true)
