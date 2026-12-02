# Passive listener for Tuya LAN discovery broadcasts (UDP 6666 = plain JSON,
# 6667 = AES-ECB with Tuya's well-known public discovery key). Sends nothing.
param([int]$Seconds = 25)

$udpKey = [System.Security.Cryptography.MD5]::Create().ComputeHash([Text.Encoding]::ASCII.GetBytes('yGAdlopoPVldABfn'))

function Decode-TuyaUdp([byte[]]$d) {
    # 55AA frame: prefix(4) seq(4) cmd(4) len(4) [retcode(4)] payload ... crc(4) suffix(4)
    if ($d.Length -lt 28 -or $d[0] -ne 0x00 -or $d[1] -ne 0x00 -or $d[2] -ne 0x55 -or $d[3] -ne 0xAA) { return $null }
    foreach ($start in 20, 16) {
        $len = $d.Length - 8 - $start
        if ($len -le 0) { continue }
        $payload = New-Object byte[] $len
        [Array]::Copy($d, $start, $payload, 0, $len)
        $text = [Text.Encoding]::UTF8.GetString($payload)
        if ($text.StartsWith('{') -and $text.EndsWith('}')) { return $text }
        if ($len % 16 -eq 0) {
            try {
                $aes = [System.Security.Cryptography.Aes]::Create()
                $aes.Mode = 'ECB'; $aes.Padding = 'PKCS7'; $aes.Key = $udpKey
                $plain = $aes.CreateDecryptor().TransformFinalBlock($payload, 0, $payload.Length)
                $text = [Text.Encoding]::UTF8.GetString($plain)
                if ($text.StartsWith('{')) { return $text }
            } catch {}
        }
    }
    return $null
}

$clients = foreach ($port in 6666, 6667) {
    $c = New-Object System.Net.Sockets.UdpClient
    $c.Client.SetSocketOption('Socket', 'ReuseAddress', $true)
    $c.Client.Bind((New-Object System.Net.IPEndPoint([System.Net.IPAddress]::Any, $port)))
    $c
}

$seen = @{}
$deadline = (Get-Date).AddSeconds($Seconds)
while ((Get-Date) -lt $deadline) {
    foreach ($c in $clients) {
        while ($c.Available -gt 0) {
            $ep = New-Object System.Net.IPEndPoint([System.Net.IPAddress]::Any, 0)
            $bytes = $c.Receive([ref]$ep)
            $json = Decode-TuyaUdp $bytes
            $key = $ep.Address.ToString()
            if (-not $seen.ContainsKey($key)) {
                $seen[$key] = [pscustomobject]@{ From = $key; Port = ($c.Client.LocalEndPoint.Port); Json = $json; RawLength = $bytes.Length }
            }
        }
    }
    Start-Sleep -Milliseconds 200
}
$clients | ForEach-Object { $_.Close() }

"Tuya broadcasters heard: $($seen.Count)"
foreach ($s in $seen.Values) {
    "--- $($s.From) (port $($s.Port), $($s.RawLength) bytes)"
    if ($s.Json) { try { $s.Json | ConvertFrom-Json | Format-List | Out-String -Width 200 } catch { $s.Json } } else { '(could not decode)' }
}
