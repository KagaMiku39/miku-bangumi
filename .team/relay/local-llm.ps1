#requires -Version 7.4
param(
    [ValidateSet('Models','Probe','Ask')][string]$Mode='Models',
    [switch]$Stream,
    [ValidateRange(1,300)][int]$TimeoutSeconds=30,
    [ValidateRange(1,4096)][int]$MaxTokens=256
)
# One explicitly approved local backend. Never pass provider errors through.
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$watch=[Diagnostics.Stopwatch]::StartNew()
$client=$timer=$null
$key=$env:MIKU_LOCAL_KEY
$base=$env:MIKU_LOCAL_URL
$model=$env:MIKU_LOCAL_MODEL
$failure='protocol'
# Use PowerShell's bundled JSON reader without implicit conversion of ISO text on 7.4.
$jsonOptions=[Newtonsoft.Json.JsonSerializerSettings]::new()
$jsonOptions.DateParseHandling='None'
$jsonOptions.MetadataPropertyHandling='Ignore'
$jsonOptions.MaxDepth=32
function Read-ObjectJson([string]$Text){
    return ,[Newtonsoft.Json.JsonConvert]::DeserializeObject($Text,[System.Dynamic.ExpandoObject],$jsonOptions)
}
function Stop-Request([string]$Code){
    $script:failure=$Code
    throw 'Stopped'
}
function Read-Reply([string]$Path,$Payload){
    $verb=if($null -eq $Payload){'GET'}else{'POST'}
    $request=[Net.Http.HttpRequestMessage]::new($verb,"$base/$Path")
    $response=$null
    try{
        if($null -ne $Payload){
            $json=$Payload|ConvertTo-Json -Depth 6 -Compress
            $request.Content=[Net.Http.StringContent]::new($json,[Text.Encoding]::UTF8,'application/json')
        }
        $response=$client.SendAsync($request,[Net.Http.HttpCompletionOption]::ResponseHeadersRead,$timer.Token).GetAwaiter().GetResult()
        $status=[int]$response.StatusCode
        if($status -in 401,403){Stop-Request 'auth'}
        if($status -eq 404){Stop-Request 'not_found'}
        if($status -eq 413){Stop-Request 'context_limit'}
        if($status -ge 300 -and $status -lt 400){Stop-Request 'redirect'}
        if($status -notin 200,400,422){Stop-Request 'http_error'}
        $content=$response.Content
        $source=$content.ReadAsStreamAsync($timer.Token).GetAwaiter().GetResult()
        $bytes=[byte[]]::new(1048577)
        $used=$lineStart=0
        $utf8=[Text.UTF8Encoding]::new($false,$true)
        :body do{
            $count=$source.ReadAsync($bytes,$used,$bytes.Length-$used,$timer.Token).GetAwaiter().GetResult()
            if($status -eq 200 -and $Payload.stream){
                # A complete [DONE] event terminates SSE even if the socket stays open.
                # Latin1 preserves byte offsets, including across split UTF-8 sequences.
                $chunk=[Text.Encoding]::Latin1.GetString($bytes,$used,$count)
                $scan=0
                while(($end=$chunk.IndexOfAny([char[]]"`r`n",$scan)) -ge 0){
                    $lf=$used+$end
                    if($utf8.GetString($bytes,$lineStart,$lf-$lineStart) -cmatch '^data:[ \t]*\[DONE\][ \t]*\r?$'){
                        $used=$lf+1
                        break body
                    }
                    $lineStart=$lf+1
                    $scan=$end+1
                }
            }
            $used+=$count
            if($used -eq $bytes.Length){Stop-Request 'response_limit'}
        }while($count)
        if($used -eq $bytes.Length){Stop-Request 'response_limit'}
        $raw=$utf8.GetString($bytes,0,$used)
        if($status -ne 200){
            if($raw -match 'context.{0,40}(length|limit|exceed|window)|too many tokens'){Stop-Request 'context_limit'}
            Stop-Request 'bad_request'
        }
        $mime=$content.Headers.ContentType.MediaType
        if($Payload.stream){
            if($mime -ne 'text/event-stream'){Stop-Request 'protocol'}
            return $raw
        }
        if($mime -ne 'application/json'){Stop-Request 'protocol'}
        return Read-ObjectJson $raw
    }finally{
        if($response){$response.Dispose()}
        $request.Dispose()
    }
}
function Read-Choice($Part,[bool]$Streaming){
    if($Part -isnot [System.Dynamic.ExpandoObject] -or $Part.error -or ($Part.model -and $Part.model -cne $model)){Stop-Request 'unexpected_reply'}
    if($Part.usage.total_tokens -is [long] -and $Part.usage.total_tokens -ge 0){
        if($key -and $Part.usage.total_tokens.ToString().Contains($key)){Stop-Request 'secret_in_output'}
        $script:result.total_tokens=$Part.usage.total_tokens
    }
    if($Part.choices -isnot [Collections.IList]){Stop-Request 'protocol'}
    if(!$Part.choices.Count -and $Streaming -and $Part.usage){return}
    if($Part.choices.Count -ne 1 -or $script:finished){Stop-Request 'protocol'}
    $choice=$Part.choices[0]
    if($choice -isnot [System.Dynamic.ExpandoObject] -or ($null -ne $choice.index -and $choice.index -ne 0)){Stop-Request 'protocol'}
    $msg=$choice.message
    if($Streaming){$msg=$choice.delta}
    if($msg -isnot [System.Dynamic.ExpandoObject]){Stop-Request 'protocol'}
    if($msg.role -and $msg.role -cne 'assistant'){Stop-Request 'protocol'}
    if($msg.tool_calls -or $msg.function_call){Stop-Request 'tools_forbidden'}
    if($null -ne $msg.content){
        if($msg.content -isnot [string]){Stop-Request 'protocol'}
        [void]$outputText.Append($msg.content)
    }
    if($choice.finish_reason){
        if($choice.finish_reason -isnot [string] -or $choice.finish_reason -cne 'stop'){Stop-Request 'incomplete'}
        $script:finished=$true
    }
}
try{
    if($base -cnotmatch '\Ahttp://(127\.0\.0\.1|\[::1\]):([1-9][0-9]{0,4})/v1\z' -or [int]$Matches[2] -gt 65535){Stop-Request 'local_url_required'}
    if($env:MIKU_LOCAL_ONLY -cne '1'){Stop-Request 'local_only_unconfirmed'}
    if($key -and $key -cnotmatch '\A[!-~]+\z'){Stop-Request 'invalid_key'}
    if($Mode -eq 'Ask'){
        if(![Console]::IsInputRedirected){Stop-Request 'stdin_required'}
        [Console]::InputEncoding=[Text.UTF8Encoding]::new($false,$true)
        $prompt=[Console]::In.ReadToEnd()
        if([string]::IsNullOrWhiteSpace($prompt)){Stop-Request 'stdin_required'}
    }
    $handler=[Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect=$handler.UseProxy=$handler.UseCookies=$false
    $client=[Net.Http.HttpClient]::new($handler)
    $client.Timeout=[Threading.Timeout]::InfiniteTimeSpan
    if($key){$client.DefaultRequestHeaders.Authorization=[Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer',$key)}
    $timer=[Threading.CancellationTokenSource]::new($TimeoutSeconds*1000)
    $list=Read-Reply 'models' $null
    if($list -isnot [System.Dynamic.ExpandoObject] -or $list.data -isnot [Collections.IList] -or $list.error){Stop-Request 'protocol'}
    $ids=@(foreach($item in $list.data){
        if($item.id -isnot [string] -or $item.id -cnotmatch '\A[A-Za-z0-9_./:@+-]{1,256}\z'){Stop-Request 'invalid_model_id'}
        $item.id
    })
    $result=[ordered]@{mode=$Mode;elapsed_ms=0}
    if($Mode -eq 'Models'){
        if($key){foreach($id in $ids){if($id.Contains($key)){Stop-Request 'secret_in_output'}}}
        $result.models=$ids
    }else{
        if(!$model -or $model -cnotin $ids){Stop-Request 'model_missing'}
        if($model -match 'cloud|remote'){Stop-Request 'remote_model'}
        if($env:MIKU_LOCAL_CONTEXT -notmatch '\A[1-9][0-9]{2,7}\z'){Stop-Request 'context_required'}
        $context=[int]$env:MIKU_LOCAL_CONTEXT
        $result.model=$model
        $result.context=$context
        $result.text_only=$true
        foreach($name in 'TOOLS','JSON'){
            $cap=[Environment]::GetEnvironmentVariable("MIKU_LOCAL_$name")
            if(!$cap){$cap='unknown'}
            if($cap -cnotin 'yes','no','unknown'){Stop-Request 'invalid_capability'}
            $result[$name.ToLowerInvariant()]=$cap
        }
        if($Mode -eq 'Probe'){
            $prompt='Reply OK.'
            $MaxTokens=32
        }
        if($key -and ($prompt.Contains($key) -or $model.Contains($key))){Stop-Request 'secret_in_input'}
        $result.input_bytes=[Text.Encoding]::UTF8.GetByteCount($prompt)
        if($result.input_bytes+$MaxTokens+512 -gt $context){Stop-Request 'context_limit'}
        $payload=@{model=$model;messages=@(@{role='user';content=$prompt});stream=[bool]$Stream;max_tokens=$MaxTokens}
        $reply=Read-Reply 'chat/completions' $payload
        $outputText=[Text.StringBuilder]::new()
        $finished=$false
        if($Stream){
            # Parse only complete OpenAI SSE data events. Do not expose partial drafts.
            $done=$false
            foreach($line in ($reply -split '\r\n?|\n')){
                if($timer.IsCancellationRequested){Stop-Request 'timeout'}
                if(!$line -or $line.StartsWith(':')){continue}
                if($done -or !$line.StartsWith('data:')){Stop-Request 'protocol'}
                $data=$line.Substring(5).Trim()
                if($data -ceq '[DONE]'){$done=$true;continue}
                Read-Choice (Read-ObjectJson $data) $true
            }
            if(!$done){Stop-Request 'incomplete'}
        }else{Read-Choice $reply $false}
        if(!$finished -or [string]::IsNullOrWhiteSpace($outputText.ToString())){Stop-Request 'incomplete'}
        $result.draft=$outputText.ToString()
    }
    $result.elapsed_ms=$watch.ElapsedMilliseconds
    if($timer.IsCancellationRequested){Stop-Request 'timeout'}
    if($key -and $result.draft -and $result.draft.Contains($key)){Stop-Request 'secret_in_output'}
    $out=$result|ConvertTo-Json -Depth 4 -Compress -EscapeHandling EscapeHtml
    $out
}catch{
    $cause=$_.Exception.GetBaseException()
    if($timer -and $timer.IsCancellationRequested){$failure='timeout'}
    elseif($cause -is [Net.Sockets.SocketException]){$failure='unavailable'}
    [Console]::Error.WriteLine("local-llm: $failure")
    exit 1
}finally{
    if($client){$client.Dispose()}
    if($timer){$timer.Dispose()}
}
exit 0
