param([string]$Endpoint)
$ErrorActionPreference='Stop'
if(!$Endpoint){
    $body=(Invoke-RestMethod -Uri 'https://api.github.com/repos/KagaMiku39/miku-bangumi/pulls/173' -TimeoutSec 15).body
    $Endpoint=[regex]::Match($body,'(?m)^WATCH_TEST_URL=(wss://[a-z0-9-]+\.trycloudflare\.com/sample)\s*$').Groups[1].Value
}
if($Endpoint -cnotmatch '\Awss://[a-z0-9-]+\.trycloudflare\.com/sample\z'){throw 'Temporary test endpoint absent or expired.'}
function Test-WatchConnection([int]$seconds){
    $ws=[Net.WebSockets.ClientWebSocket]::new()
    $timer=[Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds($seconds+18))
    try{
        $watch=[Diagnostics.Stopwatch]::StartNew()
        $null=$ws.ConnectAsync([uri]$Endpoint,$timer.Token).GetAwaiter().GetResult()
        $connect=$watch.ElapsedMilliseconds
        $segment=[ArraySegment[byte]]::new([byte[]]::new(1024))
        $watch.Restart()
        $count=0
        $played=$paused=$jumped=$false
        $prior=-1
        $last=0
        $gap=0
        $rev=0
        while($watch.Elapsed.TotalSeconds -lt $seconds){
            $msg=$ws.ReceiveAsync($segment,$timer.Token).GetAwaiter().GetResult()
            if(!$msg.EndOfMessage -or $msg.MessageType -ne 'Text'){throw 'Unexpected message'}
            $s=[Text.Encoding]::UTF8.GetString($segment.Array,0,$msg.Count)|ConvertFrom-Json
            $count++
            if($s.seq -ne $count -or $s.ms -lt 0 -or $s.ms -gt 27000 -or $s.playing -isnot [bool] -or $s.revision -lt $rev){throw 'Invalid snapshot'}
            $now=$watch.ElapsedMilliseconds
            $gap=[Math]::Max([long]$gap,[long]($now-$last))
            $last=$now
            $rev=$s.revision
            if($s.playing -and $prior -ge 0 -and $s.ms -gt $prior -and $s.ms-$prior -lt 1500){$played=$true}
            if(!$s.playing -and $s.ms -eq 5000 -and $prior -eq 5000){$paused=$true}
            if($prior -eq 5000 -and $s.ms -ge 20000){$jumped=$true}
            $prior=$s.ms
        }
        Write-Output "frames=$count connectMs=$connect maxGapMs=$gap play=$played pause=$paused seek=$jumped"
        if($count -lt $seconds*2 -or ($seconds -ge 20 -and !($played -and $paused -and $jumped))){throw 'Incomplete playback sequence'}
    }finally{$ws.Dispose();$timer.Dispose()}
}
Test-WatchConnection 22
Start-Sleep -Seconds 2
Test-WatchConnection 5
Write-Output 'PASS REQ-028 internet state and reconnect'
