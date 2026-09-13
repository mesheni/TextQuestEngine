# One-off генератор placeholder-аудио для демо «Фонарь» (16-bit PCM mono 44100).
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot 'TheLantern\audio'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$rate = 44100

function Write-Wav([string]$path, [double[]]$samples) {
    $n = $samples.Count
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $dataBytes = $n * 2
    # RIFF header
    $bw.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
    $bw.Write([int](36 + $dataBytes))
    $bw.Write([Text.Encoding]::ASCII.GetBytes('WAVE'))
    $bw.Write([Text.Encoding]::ASCII.GetBytes('fmt '))
    $bw.Write([int]16)
    $bw.Write([int16]1)      # PCM
    $bw.Write([int16]1)      # mono
    $bw.Write([int]$rate)
    $bw.Write([int]($rate * 2))
    $bw.Write([int16]2)
    $bw.Write([int16]16)
    $bw.Write([Text.Encoding]::ASCII.GetBytes('data'))
    $bw.Write([int]$dataBytes)
    foreach ($s in $samples) {
        $v = [Math]::Max(-1.0, [Math]::Min(1.0, $s))
        $bw.Write([int16][Math]::Round($v * 32767))
    }
    $bw.Flush()
    [IO.File]::WriteAllBytes($path, $ms.ToArray())
    $bw.Close()
    Write-Host "wrote $path ($n samples)"
}

# 1) main_theme: 8-секундный низкий дрон, бесшовный луп (целые числа периодов).
$len = $rate * 8
$s = New-Object 'double[]' $len
for ($i = 0; $i -lt $len; $i++) {
    $t = $i / $rate
    $v  = 0.50 * [Math]::Sin(2 * [Math]::PI * 55  * $t)
    $v += 0.28 * [Math]::Sin(2 * [Math]::PI * 110 * $t)
    $v += 0.14 * [Math]::Sin(2 * [Math]::PI * 165 * $t + 0.7)
    $tremolo = 0.75 + 0.25 * [Math]::Sin(2 * [Math]::PI * 0.5 * $t)   # 4 цикла за 8с
    $s[$i] = $v * $tremolo * 0.55
}
Write-Wav (Join-Path $dir 'main_theme.wav') $s

# 2) door_creak: 1.2с скрип — пилообразный свип 480->160 Гц с шумом и затуханием.
$len = [int]($rate * 1.2)
$s = New-Object 'double[]' $len
$rand = New-Object System.Random 42
for ($i = 0; $i -lt $len; $i++) {
    $t = $i / $rate
    $p = $t / 1.2
    $freq = 480 - 320 * $p
    $phase = ($t * $freq) % 1.0
    $saw = 2 * $phase - 1
    $noise = ($rand.NextDouble() - 0.5) * 0.18
    $env = (1 - $p) * (1 - $p)
    $s[$i] = ($saw * 0.35 + $noise) * $env * 0.7
}
Write-Wav (Join-Path $dir 'door_creak.wav') $s

# 3) whisper: 2с шёпот-шум — сглаженный белый шум с тремоло 6 Гц и fade in/out.
$len = $rate * 2
$s = New-Object 'double[]' $len
$raw = New-Object 'double[]' $len
$rand = New-Object System.Random 7
for ($i = 0; $i -lt $len; $i++) { $raw[$i] = $rand.NextDouble() * 2 - 1 }
# простое сглаживание (окно 24) — глухой «дыхательный» шум
$smooth = New-Object 'double[]' $len
for ($i = 0; $i -lt $len; $i++) {
    $acc = 0.0; $cnt = 0
    for ($j = -12; $j -le 12; $j++) {
        $k = $i + $j
        if ($k -ge 0 -and $k -lt $len) { $acc += $raw[$k]; $cnt++ }
    }
    $smooth[$i] = $acc / $cnt
}
for ($i = 0; $i -lt $len; $i++) {
    $t = $i / $rate
    $trem = 0.55 + 0.45 * [Math]::Sin(2 * [Math]::PI * 6 * $t)
    $edge = [Math]::Min([Math]::Min(1.0, $i / (0.3 * $rate)), (2.0 - $t) / 0.3)
    $s[$i] = $smooth[$i] * $trem * $edge * 2.2
}
Write-Wav (Join-Path $dir 'whisper.wav') $s
